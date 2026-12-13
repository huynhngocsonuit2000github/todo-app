using System.ComponentModel.DataAnnotations;

namespace TodoApp.Api.Contracts;

/// <summary>
/// Priority levels supported for Todo items.
/// </summary>
public enum TodoPriority
{
    Low = 0,
    Medium = 1,
    High = 2
}

/// <summary>
/// Canonical representation of a Todo item returned by the REST API.
/// </summary>
public sealed record TodoItemDto(
    int Id,
    string Title,
    string Description,
    bool IsCompleted,
    DateTime CreatedAt,
    DateTime? Deadline,
    TodoPriority Priority = TodoPriority.Medium);

/// <summary>
/// Request payload for creating a new Todo item (<c>POST /api/todos</c>).
/// </summary>
public sealed record CreateTodoRequest
{
    [Required(AllowEmptyStrings = false, ErrorMessage = "Title is required.")]
    [StringLength(
        TodoContractConstants.TitleMaxLength,
        MinimumLength = TodoContractConstants.TitleMinLength,
        ErrorMessage = "Title must be between 1 and 200 characters.")]
    public string Title { get; init; } = string.Empty;

    [StringLength(
        TodoContractConstants.DescriptionMaxLength,
        ErrorMessage = "Description must not exceed 2000 characters.")]
    public string? Description { get; init; }

    public DateTime? Deadline { get; init; }

    [EnumDataType(
        typeof(TodoPriority),
        ErrorMessage = "Priority must be one of: low, medium, high.")]
    public TodoPriority? Priority { get; init; }
}

/// <summary>
/// Request payload for replacing editable fields of an existing Todo item (<c>PUT /api/todos/{id}</c>).
/// </summary>
public sealed record UpdateTodoRequest
{
    [Required(AllowEmptyStrings = false, ErrorMessage = "Title is required.")]
    [StringLength(
        TodoContractConstants.TitleMaxLength,
        MinimumLength = TodoContractConstants.TitleMinLength,
        ErrorMessage = "Title must be between 1 and 200 characters.")]
    public string Title { get; init; } = string.Empty;

    [StringLength(
        TodoContractConstants.DescriptionMaxLength,
        ErrorMessage = "Description must not exceed 2000 characters.")]
    public string? Description { get; init; }

    [Required(ErrorMessage = "IsCompleted is required.")]
    public bool? IsCompleted { get; init; }

    public DateTime? Deadline { get; init; }

    [EnumDataType(
        typeof(TodoPriority),
        ErrorMessage = "Priority must be one of: low, medium, high.")]
    public TodoPriority? Priority { get; init; }
}

/// <summary>
/// Request payload for updating only a Todo item's completion state (<c>PATCH /api/todos/{id}/completion</c>).
/// </summary>
public sealed record UpdateTodoCompletionRequest
{
    [Required(ErrorMessage = "IsCompleted is required.")]
    public bool? IsCompleted { get; init; }
}

/// <summary>
/// Response envelope returned by <c>GET /api/todos</c>.
/// </summary>
public sealed record TodoListResponse(
    IReadOnlyList<TodoItemDto> Items,
    int TotalCount);

/// <summary>
/// Aggregate Todo counts and completion statistics returned by <c>GET /api/todos/statistics</c>.
/// </summary>
public sealed record TodoStatisticsDto(
    int TotalCount,
    int CompletedCount,
    int ActiveCount,
    int OverdueCount,
    int DueTodayCount,
    int UpcomingCount,
    int NoDeadlineCount,
    double CompletionRate,
    DateTime ComputedAtUtc);

/// <summary>
/// Canonical representation of a Subtask item returned by the REST API.
/// </summary>
public sealed record SubtaskItemDto(
    int Id,
    int TodoId,
    string Title,
    bool IsCompleted);

/// <summary>
/// Request payload for creating a new Subtask item (<c>POST /api/todos/{todoId}/subtasks</c>).
/// </summary>
public sealed record CreateSubtaskRequest
{
    [Required(AllowEmptyStrings = false, ErrorMessage = "Title is required.")]
    [StringLength(
        TodoContractConstants.TitleMaxLength,
        MinimumLength = TodoContractConstants.TitleMinLength,
        ErrorMessage = "Title must be between 1 and 200 characters.")]
    public string Title { get; init; } = string.Empty;
}

/// <summary>
/// Request payload for updating an existing Subtask item (<c>PUT /api/todos/{todoId}/subtasks/{subtaskId}</c>).
/// </summary>
public sealed record UpdateSubtaskRequest
{
    [Required(AllowEmptyStrings = false, ErrorMessage = "Title is required.")]
    [StringLength(
        TodoContractConstants.TitleMaxLength,
        MinimumLength = TodoContractConstants.TitleMinLength,
        ErrorMessage = "Title must be between 1 and 200 characters.")]
    public string Title { get; init; } = string.Empty;

    [Required(ErrorMessage = "IsCompleted is required.")]
    public bool? IsCompleted { get; init; }
}

/// <summary>
/// Request payload for updating a Subtask item's completion state (<c>PATCH /api/todos/{todoId}/subtasks/{subtaskId}/completion</c>).
/// </summary>
public sealed record UpdateSubtaskCompletionRequest
{
    [Required(ErrorMessage = "IsCompleted is required.")]
    public bool? IsCompleted { get; init; }
}

/// <summary>
/// Response envelope returned by <c>GET /api/todos/{todoId}/subtasks</c>.
/// </summary>
public sealed record SubtaskListResponse(
    IReadOnlyList<SubtaskItemDto> Items,
    int TotalCount,
    int CompletedCount,
    int CompletionPercentage);
