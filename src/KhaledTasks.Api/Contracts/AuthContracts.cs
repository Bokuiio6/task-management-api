using System.ComponentModel.DataAnnotations;
using KhaledTasks.Api.Domain;

namespace KhaledTasks.Api.Contracts;

/// <summary>Payload for creating a member account.</summary>
public sealed record RegisterRequest
{
    [Required(ErrorMessage = "Email is required.")]
    [EmailAddress(ErrorMessage = "Email must be a valid address.")]
    [MaxLength(256)]
    public string Email { get; init; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    [MinLength(8, ErrorMessage = "Password must be at least 8 characters.")]
    [MaxLength(100)]
    [RegularExpression(@"^(?=.*[A-Za-z])(?=.*\d).+$",
        ErrorMessage = "Password must contain at least one letter and one number.")]
    public string Password { get; init; } = string.Empty;

    [Required(ErrorMessage = "Full name is required.")]
    [MaxLength(120)]
    public string FullName { get; init; } = string.Empty;
}

public sealed record LoginRequest
{
    [Required(ErrorMessage = "Email is required.")]
    [EmailAddress]
    public string Email { get; init; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    public string Password { get; init; } = string.Empty;
}

public sealed record RefreshRequest
{
    [Required(ErrorMessage = "Refresh token is required.")]
    public string RefreshToken { get; init; } = string.Empty;
}

public sealed record UpdateUserRoleRequest
{
    [Required(ErrorMessage = "Role is required.")]
    public string Role { get; init; } = string.Empty;
}

public sealed record UserResponse(
    int Id,
    string Email,
    string FullName,
    string Role,
    DateTime CreatedAtUtc)
{
    public static UserResponse From(AppUser user) =>
        new(user.Id, user.Email, user.FullName, user.Role, user.CreatedAtUtc);
}

public sealed record AuthResponse(
    string AccessToken,
    DateTime AccessTokenExpiresAtUtc,
    string RefreshToken,
    DateTime RefreshTokenExpiresAtUtc,
    UserResponse User);
