using System.ComponentModel.DataAnnotations;
using KhaledTasks.Api.Domain;

namespace KhaledTasks.Api.Contracts;

public sealed record CreateTaskRequest
{
    [Required(ErrorMessage = "Title is required.")]
    [MaxLength(200)]
    public string Title { get; init; } = string.Empty;

    [MaxLength(2000)]
    public string? Description { get; init; }

    public TaskItemStatus Status { get; init; } = TaskItemStatus.Todo;

    public TaskPriority Priority { get; init; } = TaskPriority.Medium;

    public DateTime? DueDateUtc { get; init; }

    /// <summary>Admin only. Members always create tasks for themselves.</summary>
    public int? OwnerId { get; init; }
}

public sealed record UpdateTaskRequest
{
    [Required(ErrorMessage = "Title is required.")]
    [MaxLength(200)]
    public string Title { get; init; } = string.Empty;

    [MaxLength(2000)]
    public string? Description { get; init; }

    [Required(ErrorMessage = "Status is required.")]
    public TaskItemStatus? Status { get; init; }

    [Required(ErrorMessage = "Priority is required.")]
    public TaskPriority? Priority { get; init; }

    public DateTime? DueDateUtc { get; init; }
}

public sealed record UpdateTaskStatusRequest
{
    [Required(ErrorMessage = "Status is required.")]
    public TaskItemStatus? Status { get; init; }
}

public sealed record TaskResponse(
    int Id,
    string Title,
    string? Description,
    TaskItemStatus Status,
    TaskPriority Priority,
    DateTime? DueDateUtc,
    int OwnerId,
    string OwnerEmail,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public enum TaskSortField
{
    CreatedAt = 0,
    DueDate = 1,
    Priority = 2,
    Title = 3,
    Status = 4
}

public enum SortDirection
{
    Asc = 0,
    Desc = 1
}

/// <summary>Filter, sort and paging options for the task list endpoint.</summary>
public sealed class TaskQuery
{
    public TaskItemStatus? Status { get; set; }
    public TaskPriority? Priority { get; set; }

    /// <summary>Case-insensitive match against title and description.</summary>
    [MaxLength(200)]
    public string? Search { get; set; }

    public DateTime? DueFrom { get; set; }
    public DateTime? DueTo { get; set; }

    /// <summary>Admin only: restrict the list to one owner.</summary>
    public int? OwnerId { get; set; }

    public TaskSortField SortBy { get; set; } = TaskSortField.CreatedAt;
    public SortDirection SortDir { get; set; } = SortDirection.Desc;

    [Range(1, int.MaxValue, ErrorMessage = "Page must be 1 or greater.")]
    public int Page { get; set; } = 1;

    [Range(1, 100, ErrorMessage = "Page size must be between 1 and 100.")]
    public int PageSize { get; set; } = 20;
}

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}
