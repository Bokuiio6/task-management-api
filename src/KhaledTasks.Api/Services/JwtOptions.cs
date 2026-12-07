namespace KhaledTasks.Api.Services;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    /// <summary>
    /// The key shipped in appsettings.Development.json. The API refuses to start outside
    /// development while this value is still in use.
    /// </summary>
    public const string DevelopmentPlaceholderKey = "local-development-only-key-do-not-use-in-production";

    public string Issuer { get; set; } = "KhaledTasksApi";
    public string Audience { get; set; } = "KhaledTasksApiClients";
    public string Key { get; set; } = string.Empty;
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 7;
}
