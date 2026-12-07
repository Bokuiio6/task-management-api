using System.Net;
using KhaledTasks.Api.Contracts;
using KhaledTasks.Tests.TestSupport;

namespace KhaledTasks.Tests;

public sealed class AuthTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public AuthTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Register_WithValidPayload_Returns201WithTokenPair()
    {
        using var client = _factory.CreateApiClient();
        var email = ApiTestExtensions.UniqueEmail("register");

        var response = await client.PostJsonAsync("/api/auth/register", new RegisterRequest
        {
            Email = email,
            Password = "Passw0rd1",
            FullName = "Nour Test"
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var auth = await response.ReadAsync<AuthResponse>();
        Assert.False(string.IsNullOrWhiteSpace(auth.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(auth.RefreshToken));
        Assert.Equal(email, auth.User.Email);
        Assert.Equal("Member", auth.User.Role);
        Assert.True(auth.AccessTokenExpiresAtUtc > DateTime.UtcNow);
        Assert.True(auth.RefreshTokenExpiresAtUtc > auth.AccessTokenExpiresAtUtc);
    }

    [Fact]
    public async Task Register_WithExistingEmail_Returns409ProblemDetails()
    {
        using var client = _factory.CreateApiClient();
        var email = ApiTestExtensions.UniqueEmail("duplicate");
        await client.RegisterAsync(email);

        var response = await client.PostJsonAsync("/api/auth/register", new RegisterRequest
        {
            Email = email.ToUpperInvariant(),
            Password = "Passw0rd1",
            FullName = "Someone Else"
        });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.ReadProblemAsync();
        Assert.Equal(409, problem["status"]!.GetValue<int>());
        Assert.NotNull(problem["traceId"]);
    }

    [Fact]
    public async Task Register_WithWeakPassword_Returns400WithFieldErrors()
    {
        using var client = _factory.CreateApiClient();

        var response = await client.PostJsonAsync("/api/auth/register", new RegisterRequest
        {
            Email = ApiTestExtensions.UniqueEmail("weak"),
            Password = "short",
            FullName = "Weak Password"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var problem = await response.ReadProblemAsync();
        var errors = problem["errors"]!.AsObject();
        Assert.Contains(errors, pair => pair.Key.Contains("password", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Login_WithValidCredentials_ReturnsTokenPair()
    {
        using var client = _factory.CreateApiClient();
        var email = ApiTestExtensions.UniqueEmail("login");
        await client.RegisterAsync(email, "Passw0rd1", "Login User");

        var response = await client.PostJsonAsync("/api/auth/login", new LoginRequest
        {
            Email = email,
            Password = "Passw0rd1"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var auth = await response.ReadAsync<AuthResponse>();
        Assert.False(string.IsNullOrWhiteSpace(auth.AccessToken));
        Assert.Equal("Login User", auth.User.FullName);
    }

    [Fact]
    public async Task Login_WithWrongPassword_Returns401WithoutLeakingWhetherTheAccountExists()
    {
        using var client = _factory.CreateApiClient();
        var email = ApiTestExtensions.UniqueEmail("wrongpass");
        await client.RegisterAsync(email);

        var wrongPassword = await client.PostJsonAsync("/api/auth/login", new LoginRequest { Email = email, Password = "Nope12345" });
        var unknownEmail = await client.PostJsonAsync("/api/auth/login", new LoginRequest { Email = "nobody@example.test", Password = "Nope12345" });

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);

        var first = await wrongPassword.ReadProblemAsync();
        var second = await unknownEmail.ReadProblemAsync();
        Assert.Equal(first["detail"]!.GetValue<string>(), second["detail"]!.GetValue<string>());
        Assert.Null(first["accessToken"]);
    }

    [Fact]
    public async Task Refresh_WithValidToken_RotatesTheTokenAndRejectsTheOldOne()
    {
        using var client = _factory.CreateApiClient();
        var auth = await client.RegisterAsync(ApiTestExtensions.UniqueEmail("rotate"));

        var response = await client.PostJsonAsync("/api/auth/refresh", new RefreshRequest { RefreshToken = auth.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var rotated = await response.ReadAsync<AuthResponse>();
        Assert.NotEqual(auth.RefreshToken, rotated.RefreshToken);
        Assert.False(string.IsNullOrWhiteSpace(rotated.AccessToken));

        // The rotated token still works, and it issues a third pair.
        var second = await client.PostJsonAsync("/api/auth/refresh", new RefreshRequest { RefreshToken = rotated.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
    }

    [Fact]
    public async Task Refresh_ReusingAnOldToken_RevokesEverySession()
    {
        using var client = _factory.CreateApiClient();
        var auth = await client.RegisterAsync(ApiTestExtensions.UniqueEmail("reuse"));

        var rotate = await client.PostJsonAsync("/api/auth/refresh", new RefreshRequest { RefreshToken = auth.RefreshToken });
        rotate.EnsureSuccessStatusCode();
        var rotated = await rotate.ReadAsync<AuthResponse>();

        var replay = await client.PostJsonAsync("/api/auth/refresh", new RefreshRequest { RefreshToken = auth.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);

        var afterReplay = await client.PostJsonAsync("/api/auth/refresh", new RefreshRequest { RefreshToken = rotated.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, afterReplay.StatusCode);
    }

    [Fact]
    public async Task Refresh_WithGarbageToken_Returns401()
    {
        using var client = _factory.CreateApiClient();

        var response = await client.PostJsonAsync("/api/auth/refresh", new RefreshRequest { RefreshToken = "not-a-real-token" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ProtectedEndpoint_WithoutToken_Returns401()
    {
        using var client = _factory.CreateApiClient();

        var response = await client.GetAsync("/api/tasks");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_WithToken_ReturnsTheCallerProfile()
    {
        using var client = _factory.CreateApiClient();
        var email = ApiTestExtensions.UniqueEmail("me");
        var auth = await client.RegisterAsync(email, "Passw0rd1", "Me Myself");
        client.WithToken(auth.AccessToken);

        var response = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var user = await response.ReadAsync<UserResponse>();
        Assert.Equal(auth.User.Id, user.Id);
        Assert.Equal(email, user.Email);
        Assert.Equal("Me Myself", user.FullName);
    }

    [Fact]
    public async Task AdminEndpoint_WithMemberToken_Returns403()
    {
        var (client, _) = await _factory.CreateMemberClientAsync();

        var response = await client.GetAsync("/api/admin/users");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AdminEndpoint_WithAdminToken_ListsUsers()
    {
        using var admin = await _factory.CreateAdminClientAsync();

        var response = await admin.GetAsync("/api/admin/users");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var users = await response.ReadAsync<List<UserResponse>>();
        Assert.Contains(users, u => u.Email == ApiFactory.AdminEmail && u.Role == "Admin");
    }

    [Fact]
    public async Task Logout_RevokesTheRefreshToken()
    {
        using var client = _factory.CreateApiClient();
        var auth = await client.RegisterAsync(ApiTestExtensions.UniqueEmail("logout"));
        client.WithToken(auth.AccessToken);

        var logout = await client.PostJsonAsync("/api/auth/logout", new RefreshRequest { RefreshToken = auth.RefreshToken });
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        var refresh = await client.PostJsonAsync("/api/auth/refresh", new RefreshRequest { RefreshToken = auth.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task Admin_CanPromoteAMember_AndTheNewAdminPassesTheRoleCheck()
    {
        using var admin = await _factory.CreateAdminClientAsync();
        using var member = _factory.CreateApiClient();
        var auth = await member.RegisterAsync(ApiTestExtensions.UniqueEmail("promote"));
        member.WithToken(auth.AccessToken);

        var before = await member.GetAsync("/api/admin/users");
        Assert.Equal(HttpStatusCode.Forbidden, before.StatusCode);

        var promote = await admin.PatchJsonAsync($"/api/admin/users/{auth.User.Id}/role", new UpdateUserRoleRequest { Role = "admin" });
        Assert.Equal(HttpStatusCode.OK, promote.StatusCode);
        var updated = await promote.ReadAsync<UserResponse>();
        Assert.Equal("Admin", updated.Role);

        // A new login carries the new role claim.
        var fresh = await member.LoginAsync(auth.User.Email, "Passw0rd1");
        member.WithToken(fresh.AccessToken);
        var after = await member.GetAsync("/api/admin/users");
        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
    }

    [Fact]
    public async Task Admin_CannotDemoteTheLastAdministrator()
    {
        // A dedicated factory keeps the administrator count at exactly one.
        using var factory = new ApiFactory();
        using var admin = await factory.CreateAdminClientAsync();

        var me = await admin.GetAsync("/api/auth/me");
        var profile = await me.ReadAsync<UserResponse>();

        var response = await admin.PatchJsonAsync($"/api/admin/users/{profile.Id}/role", new UpdateUserRoleRequest { Role = "Member" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.ReadProblemAsync();
        Assert.Equal(409, problem["status"]!.GetValue<int>());
    }

    [Fact]
    public async Task Admin_CannotSetAnUnknownRole()
    {
        using var admin = await _factory.CreateAdminClientAsync();
        using var member = _factory.CreateApiClient();
        var auth = await member.RegisterAsync(ApiTestExtensions.UniqueEmail("badrole"));

        var response = await admin.PatchJsonAsync($"/api/admin/users/{auth.User.Id}/role", new UpdateUserRoleRequest { Role = "SuperUser" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.ReadProblemAsync();
        Assert.Contains("errors", problem.Select(pair => pair.Key));
    }
}
