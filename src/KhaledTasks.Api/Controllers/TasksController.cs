using KhaledTasks.Api.Contracts;
using KhaledTasks.Api.Infrastructure;
using KhaledTasks.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KhaledTasks.Api.Controllers;

/// <summary>
/// Task management. Members only see and change their own tasks; administrators see
/// every task and can filter by owner.
/// </summary>
[ApiController]
[Route("api/tasks")]
[Authorize]
[Produces("application/json")]
public sealed class TasksController : ControllerBase
{
    private readonly ITaskService _tasks;

    public TasksController(ITaskService tasks) => _tasks = tasks;

    /// <summary>Returns a filtered, sorted and paged list of tasks visible to the caller.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<TaskResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<PagedResult<TaskResponse>>> GetTasks([FromQuery] TaskQuery query, CancellationToken cancellationToken) =>
        Ok(await _tasks.GetTasksAsync(query, User.GetCurrentUser(), cancellationToken));

    /// <summary>Returns one task by id.</summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(TaskResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TaskResponse>> GetTask(int id, CancellationToken cancellationToken) =>
        Ok(await _tasks.GetByIdAsync(id, User.GetCurrentUser(), cancellationToken));

    /// <summary>Creates a task owned by the caller. Admins may set ownerId explicitly.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(TaskResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<TaskResponse>> CreateTask([FromBody] CreateTaskRequest request, CancellationToken cancellationToken)
    {
        var created = await _tasks.CreateAsync(request, User.GetCurrentUser(), cancellationToken);
        return CreatedAtAction(nameof(GetTask), new { id = created.Id }, created);
    }

    /// <summary>Replaces the editable fields of a task.</summary>
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(TaskResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TaskResponse>> UpdateTask(int id, [FromBody] UpdateTaskRequest request, CancellationToken cancellationToken) =>
        Ok(await _tasks.UpdateAsync(id, request, User.GetCurrentUser(), cancellationToken));

    /// <summary>Moves a task to another status without touching the other fields.</summary>
    [HttpPatch("{id:int}/status")]
    [ProducesResponseType(typeof(TaskResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TaskResponse>> UpdateStatus(int id, [FromBody] UpdateTaskStatusRequest request, CancellationToken cancellationToken) =>
        Ok(await _tasks.UpdateStatusAsync(id, request, User.GetCurrentUser(), cancellationToken));

    /// <summary>Deletes a task.</summary>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteTask(int id, CancellationToken cancellationToken)
    {
        await _tasks.DeleteAsync(id, User.GetCurrentUser(), cancellationToken);
        return NoContent();
    }
}
