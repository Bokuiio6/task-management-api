using System.Globalization;
using System.Security.Claims;
using KhaledTasks.Api.Domain;

namespace KhaledTasks.Api.Infrastructure;

/// <summary>The authenticated caller, projected out of the JWT claims.</summary>
public readonly record struct CurrentUser(int Id, string Email, string Role)
{
    public bool IsAdmin => string.Equals(Role, UserRoles.Admin, StringComparison.OrdinalIgnoreCase);
}

public static class ClaimsPrincipalExtensions
{
    public static CurrentUser GetCurrentUser(this ClaimsPrincipal principal)
    {
        var rawId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(rawId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
        {
            throw new AuthenticationFailedException("The access token is missing a usable subject claim.");
        }

        return new CurrentUser(
            id,
            principal.FindFirstValue(ClaimTypes.Email) ?? string.Empty,
            principal.FindFirstValue(ClaimTypes.Role) ?? UserRoles.Member);
    }
}
