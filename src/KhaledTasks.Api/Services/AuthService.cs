using KhaledTasks.Api.Contracts;
using KhaledTasks.Api.Data;
using KhaledTasks.Api.Domain;
using KhaledTasks.Api.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KhaledTasks.Api.Services;

public interface IAuthService
{
    Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken);
    Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken);
    Task<AuthResponse> RefreshAsync(RefreshRequest request, CancellationToken cancellationToken);
    Task LogoutAsync(int userId, RefreshRequest request, CancellationToken cancellationToken);
    Task<UserResponse> GetMeAsync(int userId, CancellationToken cancellationToken);
    Task<IReadOnlyList<UserResponse>> GetUsersAsync(CancellationToken cancellationToken);
    Task<UserResponse> ChangeRoleAsync(int userId, UpdateUserRoleRequest request, CancellationToken cancellationToken);
}

public sealed class AuthService : IAuthService
{
    private readonly AppDbContext _db;
    private readonly ITokenService _tokens;
    private readonly IPasswordHasher<AppUser> _hasher;
    private readonly TimeProvider _clock;
    private readonly JwtOptions _options;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        AppDbContext db,
        ITokenService tokens,
        IPasswordHasher<AppUser> hasher,
        TimeProvider clock,
        IOptions<JwtOptions> options,
        ILogger<AuthService> logger)
    {
        _db = db;
        _tokens = tokens;
        _hasher = hasher;
        _clock = clock;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim();
        var normalized = email.ToLowerInvariant();

        if (await _db.Users.AnyAsync(u => u.NormalizedEmail == normalized, cancellationToken))
        {
            throw new ConflictException($"An account with the email '{email}' already exists.");
        }

        var now = UtcNow;
        var user = new AppUser
        {
            Email = email,
            NormalizedEmail = normalized,
            FullName = request.FullName.Trim(),
            Role = UserRoles.Member,
            CreatedAtUtc = now
        };
        user.PasswordHash = _hasher.HashPassword(user, request.Password);

        _db.Users.Add(user);
        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Registered new member account {UserId}", user.Id);

        return await IssueTokensAsync(user, cancellationToken);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var normalized = request.Email.Trim().ToLowerInvariant();
        var user = await _db.Users.SingleOrDefaultAsync(u => u.NormalizedEmail == normalized, cancellationToken);

        // Same message for "no such user" and "wrong password" so the endpoint does not
        // reveal which emails are registered.
        if (user is null)
        {
            throw new AuthenticationFailedException("Invalid email or password.");
        }

        var verification = _hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verification == PasswordVerificationResult.Failed)
        {
            throw new AuthenticationFailedException("Invalid email or password.");
        }

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = _hasher.HashPassword(user, request.Password);
            await _db.SaveChangesAsync(cancellationToken);
        }

        return await IssueTokensAsync(user, cancellationToken);
    }

    public async Task<AuthResponse> RefreshAsync(RefreshRequest request, CancellationToken cancellationToken)
    {
        var hash = _tokens.HashRefreshToken(request.RefreshToken);
        var stored = await _db.RefreshTokens
            .Include(t => t.User)
            .SingleOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);

        if (stored is null)
        {
            throw new AuthenticationFailedException("The refresh token is not valid.");
        }

        var now = UtcNow;

        if (stored.RevokedAtUtc is not null)
        {
            // A rotated token came back: assume it leaked and revoke every session of that user.
            _logger.LogWarning("Refresh token reuse detected for user {UserId}; revoking all sessions", stored.UserId);
            await RevokeAllAsync(stored.UserId, cancellationToken);
            throw new AuthenticationFailedException("The refresh token was already used. All sessions were revoked, sign in again.");
        }

        if (stored.ExpiresAtUtc <= now)
        {
            throw new AuthenticationFailedException("The refresh token has expired.");
        }

        var user = stored.User ?? throw new AuthenticationFailedException("The refresh token is not valid.");

        var access = _tokens.CreateAccessToken(user, now);
        var newRefresh = _tokens.CreateRefreshToken();
        var newHash = _tokens.HashRefreshToken(newRefresh);

        stored.RevokedAtUtc = now;
        stored.ReplacedByTokenHash = newHash;
        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = newHash,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddDays(_options.RefreshTokenDays)
        });
        await _db.SaveChangesAsync(cancellationToken);

        return new AuthResponse(access.Token, access.ExpiresAtUtc, newRefresh,
            now.AddDays(_options.RefreshTokenDays), UserResponse.From(user));
    }

    public async Task LogoutAsync(int userId, RefreshRequest request, CancellationToken cancellationToken)
    {
        var hash = _tokens.HashRefreshToken(request.RefreshToken);
        var stored = await _db.RefreshTokens
            .SingleOrDefaultAsync(t => t.TokenHash == hash && t.UserId == userId, cancellationToken);

        // Logout is idempotent: an unknown or already revoked token still ends with 204.
        if (stored is null || stored.RevokedAtUtc is not null)
        {
            return;
        }

        stored.RevokedAtUtc = UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<UserResponse> GetMeAsync(int userId, CancellationToken cancellationToken)
    {
        var user = await _db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, cancellationToken)
                   ?? throw new ResourceNotFoundException($"User {userId} was not found.");

        return UserResponse.From(user);
    }

    public async Task<IReadOnlyList<UserResponse>> GetUsersAsync(CancellationToken cancellationToken)
    {
        var users = await _db.Users.AsNoTracking()
            .OrderBy(u => u.Id)
            .Select(u => new UserResponse(u.Id, u.Email, u.FullName, u.Role, u.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return users;
    }

    public async Task<UserResponse> ChangeRoleAsync(int userId, UpdateUserRoleRequest request, CancellationToken cancellationToken)
    {
        if (!UserRoles.IsValid(request.Role))
        {
            throw new ValidationFailedException(new Dictionary<string, string[]>
            {
                [nameof(request.Role)] = new[] { $"Role must be one of: {string.Join(", ", UserRoles.All)}." }
            });
        }

        var user = await _db.Users.SingleOrDefaultAsync(u => u.Id == userId, cancellationToken)
                   ?? throw new ResourceNotFoundException($"User {userId} was not found.");

        var newRole = UserRoles.Normalize(request.Role);
        if (string.Equals(user.Role, newRole, StringComparison.Ordinal))
        {
            return UserResponse.From(user);
        }

        if (string.Equals(user.Role, UserRoles.Admin, StringComparison.Ordinal))
        {
            var admins = await _db.Users.CountAsync(u => u.Role == UserRoles.Admin, cancellationToken);
            if (admins <= 1)
            {
                throw new ConflictException("The last administrator cannot be demoted.");
            }
        }

        user.Role = newRole;
        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Changed role of user {UserId} to {Role}", user.Id, newRole);

        return UserResponse.From(user);
    }

    private DateTime UtcNow => _clock.GetUtcNow().UtcDateTime;

    private async Task<AuthResponse> IssueTokensAsync(AppUser user, CancellationToken cancellationToken)
    {
        var now = UtcNow;
        var access = _tokens.CreateAccessToken(user, now);
        var refresh = _tokens.CreateRefreshToken();
        var refreshExpiresAt = now.AddDays(_options.RefreshTokenDays);

        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = _tokens.HashRefreshToken(refresh),
            CreatedAtUtc = now,
            ExpiresAtUtc = refreshExpiresAt
        });
        await _db.SaveChangesAsync(cancellationToken);

        return new AuthResponse(access.Token, access.ExpiresAtUtc, refresh, refreshExpiresAt, UserResponse.From(user));
    }

    private async Task RevokeAllAsync(int userId, CancellationToken cancellationToken)
    {
        var now = UtcNow;
        var active = await _db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);

        foreach (var token in active)
        {
            token.RevokedAtUtc = now;
        }

        await _db.SaveChangesAsync(cancellationToken);
    }
}
