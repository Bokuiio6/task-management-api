using KhaledTasks.Api.Contracts;
using KhaledTasks.Api.Data;
using KhaledTasks.Api.Domain;
using KhaledTasks.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace KhaledTasks.Api.Services;

public interface ITaskService
{
    Task<PagedResult<TaskResponse>> GetTasksAsync(TaskQuery query, CurrentUser currentUser, CancellationToken cancellationToken);
    Task<TaskResponse> GetByIdAsync(int id, CurrentUser currentUser, CancellationToken cancellationToken);
    Task<TaskResponse> CreateAsync(CreateTaskRequest request, CurrentUser currentUser, CancellationToken cancellationToken);
    Task<TaskResponse> UpdateAsync(int id, UpdateTaskRequest request, CurrentUser currentUser, CancellationToken cancellationToken);
    Task<TaskResponse> UpdateStatusAsync(int id, UpdateTaskStatusRequest request, CurrentUser currentUser, CancellationToken cancellationToken);
    Task DeleteAsync(int id, CurrentUser currentUser, CancellationToken cancellationToken);
}

public sealed class TaskService : ITaskService
{
    private readonly AppDbContext _db;
    private readonly TimeProvider _clock;

    public TaskService(AppDbContext db, TimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<PagedResult<TaskResponse>> GetTasksAsync(TaskQuery query, CurrentUser currentUser, CancellationToken cancellationToken)
    {
        var tasks = _db.Tasks.AsNoTracking();

        // Ownership rule: a member only ever sees their own tasks; an admin sees everything
        // and may narrow the list with ?ownerId=.
        if (!currentUser.IsAdmin)
        {
            tasks = tasks.Where(t => t.OwnerId == currentUser.Id);
        }
        else if (query.OwnerId is not null)
        {
            tasks = tasks.Where(t => t.OwnerId == query.OwnerId);
        }

        if (query.Status is not null)
        {
            tasks = tasks.Where(t => t.Status == query.Status);
        }

        if (query.Priority is not null)
        {
            tasks = tasks.Where(t => t.Priority == query.Priority);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = $"%{query.Search.Trim()}%";
            tasks = tasks.Where(t => EF.Functions.Like(t.Title, term)
                                     || (t.Description != null && EF.Functions.Like(t.Description, term)));
        }

        if (query.DueFrom is not null)
        {
            tasks = tasks.Where(t => t.DueDateUtc != null && t.DueDateUtc >= query.DueFrom);
        }

        if (query.DueTo is not null)
        {
            tasks = tasks.Where(t => t.DueDateUtc != null && t.DueDateUtc <= query.DueTo);
        }

        var totalCount = await tasks.CountAsync(cancellationToken);

        var page = query.Page < 1 ? 1 : query.Page;
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var items = await ApplySort(tasks, query.SortBy, query.SortDir)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(t => new TaskResponse(
                t.Id, t.Title, t.Description, t.Status, t.Priority, t.DueDateUtc,
                t.OwnerId, t.Owner!.Email, t.CreatedAtUtc, t.UpdatedAtUtc))
            .ToListAsync(cancellationToken);

        return new PagedResult<TaskResponse>(items, page, pageSize, totalCount);
    }

    public async Task<TaskResponse> GetByIdAsync(int id, CurrentUser currentUser, CancellationToken cancellationToken)
    {
        var task = await FindAuthorizedAsync(id, currentUser, tracking: false, cancellationToken);
        return ToResponse(task);
    }

    public async Task<TaskResponse> CreateAsync(CreateTaskRequest request, CurrentUser currentUser, CancellationToken cancellationToken)
    {
        var ownerId = currentUser.Id;

        if (request.OwnerId is not null && request.OwnerId != currentUser.Id)
        {
            if (!currentUser.IsAdmin)
            {
                throw new ForbiddenOperationException("Members can only create tasks for themselves.");
            }

            var ownerExists = await _db.Users.AnyAsync(u => u.Id == request.OwnerId, cancellationToken);
            if (!ownerExists)
            {
                throw new ValidationFailedException(new Dictionary<string, string[]>
                {
                    [nameof(request.OwnerId)] = new[] { $"User {request.OwnerId} does not exist." }
                });
            }

            ownerId = request.OwnerId.Value;
        }

        var now = UtcNow;
        var task = new TaskItem
        {
            Title = request.Title.Trim(),
            Description = NormalizeDescription(request.Description),
            Status = request.Status,
            Priority = request.Priority,
            DueDateUtc = request.DueDateUtc?.ToUniversalTime(),
            OwnerId = ownerId,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        _db.Tasks.Add(task);
        await _db.SaveChangesAsync(cancellationToken);

        var created = await _db.Tasks.AsNoTracking()
            .Include(t => t.Owner)
            .SingleAsync(t => t.Id == task.Id, cancellationToken);

        return ToResponse(created);
    }

    public async Task<TaskResponse> UpdateAsync(int id, UpdateTaskRequest request, CurrentUser currentUser, CancellationToken cancellationToken)
    {
        var task = await FindAuthorizedAsync(id, currentUser, tracking: true, cancellationToken);

        task.Title = request.Title.Trim();
        task.Description = NormalizeDescription(request.Description);
        task.Status = request.Status!.Value;
        task.Priority = request.Priority!.Value;
        task.DueDateUtc = request.DueDateUtc?.ToUniversalTime();
        task.UpdatedAtUtc = UtcNow;

        await _db.SaveChangesAsync(cancellationToken);
        return ToResponse(task);
    }

    public async Task<TaskResponse> UpdateStatusAsync(int id, UpdateTaskStatusRequest request, CurrentUser currentUser, CancellationToken cancellationToken)
    {
        var task = await FindAuthorizedAsync(id, currentUser, tracking: true, cancellationToken);

        task.Status = request.Status!.Value;
        task.UpdatedAtUtc = UtcNow;

        await _db.SaveChangesAsync(cancellationToken);
        return ToResponse(task);
    }

    public async Task DeleteAsync(int id, CurrentUser currentUser, CancellationToken cancellationToken)
    {
        var task = await FindAuthorizedAsync(id, currentUser, tracking: true, cancellationToken);

        _db.Tasks.Remove(task);
        await _db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Loads a task and enforces ownership. A member asking for somebody else's task gets
    /// 404 rather than 403, so the API does not confirm that the task exists.
    /// </summary>
    private async Task<TaskItem> FindAuthorizedAsync(int id, CurrentUser currentUser, bool tracking, CancellationToken cancellationToken)
    {
        var query = tracking ? _db.Tasks : _db.Tasks.AsNoTracking();
        var task = await query.Include(t => t.Owner).SingleOrDefaultAsync(t => t.Id == id, cancellationToken);

        if (task is null || (!currentUser.IsAdmin && task.OwnerId != currentUser.Id))
        {
            throw new ResourceNotFoundException($"Task {id} was not found.");
        }

        return task;
    }

    private static IQueryable<TaskItem> ApplySort(IQueryable<TaskItem> tasks, TaskSortField sortBy, SortDirection direction) =>
        (sortBy, direction) switch
        {
            (TaskSortField.CreatedAt, SortDirection.Asc) => tasks.OrderBy(t => t.CreatedAtUtc).ThenBy(t => t.Id),
            (TaskSortField.CreatedAt, _) => tasks.OrderByDescending(t => t.CreatedAtUtc).ThenByDescending(t => t.Id),
            (TaskSortField.DueDate, SortDirection.Asc) => tasks.OrderBy(t => t.DueDateUtc == null).ThenBy(t => t.DueDateUtc).ThenBy(t => t.Id),
            (TaskSortField.DueDate, _) => tasks.OrderBy(t => t.DueDateUtc == null).ThenByDescending(t => t.DueDateUtc).ThenByDescending(t => t.Id),
            (TaskSortField.Priority, SortDirection.Asc) => tasks.OrderBy(t => t.Priority).ThenBy(t => t.Id),
            (TaskSortField.Priority, _) => tasks.OrderByDescending(t => t.Priority).ThenByDescending(t => t.Id),
            (TaskSortField.Title, SortDirection.Asc) => tasks.OrderBy(t => t.Title).ThenBy(t => t.Id),
            (TaskSortField.Title, _) => tasks.OrderByDescending(t => t.Title).ThenByDescending(t => t.Id),
            (TaskSortField.Status, SortDirection.Asc) => tasks.OrderBy(t => t.Status).ThenBy(t => t.Id),
            _ => tasks.OrderByDescending(t => t.Status).ThenByDescending(t => t.Id)
        };

    private static string? NormalizeDescription(string? description) =>
        string.IsNullOrWhiteSpace(description) ? null : description.Trim();

    private static TaskResponse ToResponse(TaskItem task) =>
        new(task.Id, task.Title, task.Description, task.Status, task.Priority, task.DueDateUtc,
            task.OwnerId, task.Owner?.Email ?? string.Empty, task.CreatedAtUtc, task.UpdatedAtUtc);

    private DateTime UtcNow => _clock.GetUtcNow().UtcDateTime;
}
