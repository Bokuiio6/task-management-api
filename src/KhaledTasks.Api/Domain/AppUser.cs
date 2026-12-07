namespace KhaledTasks.Api.Domain;

/// <summary>Application user. Passwords are stored only as a salted hash.</summary>
public sealed class AppUser
{
    public int Id { get; set; }
    public string Email { get; set; } = string.Empty;

    /// <summary>Lower-cased email used for the unique index and lookups.</summary>
    public string NormalizedEmail { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string Role { get; set; } = UserRoles.Member;
    public DateTime CreatedAtUtc { get; set; }

    public ICollection<TaskItem> Tasks { get; set; } = new List<TaskItem>();
    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
}

/// <summary>The two roles the API understands.</summary>
public static class UserRoles
{
    public const string Admin = "Admin";
    public const string Member = "Member";

    public static readonly IReadOnlyList<string> All = new[] { Admin, Member };

    public static bool IsValid(string? role) =>
        !string.IsNullOrWhiteSpace(role) && All.Contains(role.Trim(), StringComparer.OrdinalIgnoreCase);

    public static string Normalize(string role) =>
        All.First(r => string.Equals(r, role.Trim(), StringComparison.OrdinalIgnoreCase));
}
