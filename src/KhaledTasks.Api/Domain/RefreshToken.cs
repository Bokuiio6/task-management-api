namespace KhaledTasks.Api.Domain;

/// <summary>
/// A rotating refresh token. Only the SHA-256 hash of the token is stored, so a
/// database leak cannot be replayed as a live session.
/// </summary>
public sealed class RefreshToken
{
    public int Id { get; set; }
    public string TokenHash { get; set; } = string.Empty;

    public int UserId { get; set; }
    public AppUser? User { get; set; }

    public DateTime CreatedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }

    /// <summary>Hash of the token that replaced this one during rotation.</summary>
    public string? ReplacedByTokenHash { get; set; }

    public bool IsActive(DateTime utcNow) => RevokedAtUtc is null && ExpiresAtUtc > utcNow;
}
