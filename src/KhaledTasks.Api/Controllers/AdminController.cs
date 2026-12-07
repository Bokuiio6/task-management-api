using KhaledTasks.Api.Contracts;
using KhaledTasks.Api.Domain;
using KhaledTasks.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KhaledTasks.Api.Controllers;

/// <summary>Administrator-only user management.</summary>
[ApiController]
[Route("api/admin")]
[Authorize(Roles = UserRoles.Admin)]
[Produces("application/json")]
public sealed class AdminController : ControllerBase
{
    private readonly IAuthService _auth;

    public AdminController(IAuthService auth) => _auth = auth;

    /// <summary>Lists every registered user.</summary>
    [HttpGet("users")]
    [ProducesResponseType(typeof(IReadOnlyList<UserResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<UserResponse>>> GetUsers(CancellationToken cancellationToken) =>
        Ok(await _auth.GetUsersAsync(cancellationToken));

    /// <summary>Promotes a member to admin or demotes an admin to member.</summary>
    [HttpPatch("users/{id:int}/role")]
    [ProducesResponseType(typeof(UserResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UserResponse>> ChangeRole(int id, [FromBody] UpdateUserRoleRequest request, CancellationToken cancellationToken) =>
        Ok(await _auth.ChangeRoleAsync(id, request, cancellationToken));
}
