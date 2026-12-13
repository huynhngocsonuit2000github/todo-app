using System.ComponentModel.DataAnnotations;

namespace TodoApp.Api.Contracts;

/// <summary>
/// Canonical representation of a Category returned by the REST API.
/// </summary>
public sealed record CategoryDto(
    int Id,
    string Name,
    string Color);

/// <summary>
/// Request payload for creating a new Category (<c>POST /api/categories</c>).
/// </summary>
public sealed record CreateCategoryRequest
{
    [Required(AllowEmptyStrings = false, ErrorMessage = "Name is required.")]
    [StringLength(
        TodoContractConstants.CategoryNameMaxLength,
        MinimumLength = TodoContractConstants.CategoryNameMinLength,
        ErrorMessage = "Name must be between 1 and 100 characters.")]
    public string Name { get; init; } = string.Empty;

    [Required(AllowEmptyStrings = false, ErrorMessage = "Color is required.")]
    [StringLength(
        TodoContractConstants.ColorMaxLength,
        ErrorMessage = "Color must not exceed 20 characters.")]
    public string Color { get; init; } = "#3b82f6";
}

/// <summary>
/// Request payload for updating an existing Category (<c>PUT /api/categories/{id}</c>).
/// </summary>
public sealed record UpdateCategoryRequest
{
    [Required(AllowEmptyStrings = false, ErrorMessage = "Name is required.")]
    [StringLength(
        TodoContractConstants.CategoryNameMaxLength,
        MinimumLength = TodoContractConstants.CategoryNameMinLength,
        ErrorMessage = "Name must be between 1 and 100 characters.")]
    public string Name { get; init; } = string.Empty;

    [Required(AllowEmptyStrings = false, ErrorMessage = "Color is required.")]
    [StringLength(
        TodoContractConstants.ColorMaxLength,
        ErrorMessage = "Color must not exceed 20 characters.")]
    public string Color { get; init; } = "#3b82f6";
}

/// <summary>
/// Canonical representation of a Tag returned by the REST API.
/// </summary>
public sealed record TagDto(
    int Id,
    string Name,
    string Color);

/// <summary>
/// Request payload for creating a new Tag (<c>POST /api/tags</c>).
/// </summary>
public sealed record CreateTagRequest
{
    [Required(AllowEmptyStrings = false, ErrorMessage = "Name is required.")]
    [StringLength(
        TodoContractConstants.TagNameMaxLength,
        MinimumLength = TodoContractConstants.TagNameMinLength,
        ErrorMessage = "Name must be between 1 and 100 characters.")]
    public string Name { get; init; } = string.Empty;

    [Required(AllowEmptyStrings = false, ErrorMessage = "Color is required.")]
    [StringLength(
        TodoContractConstants.ColorMaxLength,
        ErrorMessage = "Color must not exceed 20 characters.")]
    public string Color { get; init; } = "#10b981";
}

/// <summary>
/// Request payload for updating an existing Tag (<c>PUT /api/tags/{id}</c>).
/// </summary>
public sealed record UpdateTagRequest
{
    [Required(AllowEmptyStrings = false, ErrorMessage = "Name is required.")]
    [StringLength(
        TodoContractConstants.TagNameMaxLength,
        MinimumLength = TodoContractConstants.TagNameMinLength,
        ErrorMessage = "Name must be between 1 and 100 characters.")]
    public string Name { get; init; } = string.Empty;

    [Required(AllowEmptyStrings = false, ErrorMessage = "Color is required.")]
    [StringLength(
        TodoContractConstants.ColorMaxLength,
        ErrorMessage = "Color must not exceed 20 characters.")]
    public string Color { get; init; } = "#10b981";
}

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
/// Workflow status levels supported for Todo items.
/// </summary>
public enum TodoStatus
{
    Todo = 0,
    InProgress = 1,
    Done = 2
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
    TodoPriority Priority = TodoPriority.Medium,
    int? CategoryId = null,
    CategoryDto? Category = null,
    IReadOnlyList<TagDto>? Tags = null,
    TodoStatus Status = TodoStatus.Todo);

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

    [Range(
        TodoContractConstants.MinId,
        int.MaxValue,
        ErrorMessage = "CategoryId must be a positive integer.")]
    public int? CategoryId { get; init; }

    public IReadOnlyList<int>? TagIds { get; init; }

    [EnumDataType(
        typeof(TodoStatus),
        ErrorMessage = "Status must be one of: todo, inProgress, done.")]
    public TodoStatus? Status { get; init; }
}

/// <summary>
/// Request payload for updating an existing Todo item (<c>PUT /api/todos/{id}</c>).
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

    [Range(
        TodoContractConstants.MinId,
        int.MaxValue,
        ErrorMessage = "CategoryId must be a positive integer.")]
    public int? CategoryId { get; init; }

    public IReadOnlyList<int>? TagIds { get; init; }

    [EnumDataType(
        typeof(TodoStatus),
        ErrorMessage = "Status must be one of: todo, inProgress, done.")]
    public TodoStatus? Status { get; init; }
}

/// <summary>
/// Request payload for updating only a Todo item's completion status (<c>PATCH /api/todos/{id}/completion</c>).
/// </summary>
public sealed record UpdateTodoCompletionRequest
{
    [Required(ErrorMessage = "IsCompleted is required.")]
    public bool? IsCompleted { get; init; }
}

/// <summary>
/// Request payload for updating a Todo item's workflow status (<c>PATCH /api/todos/{id}/status</c>).
/// </summary>
public sealed record UpdateTodoStatusRequest
{
    [Required(ErrorMessage = "Status is required.")]
    [EnumDataType(
        typeof(TodoStatus),
        ErrorMessage = "Status must be one of: todo, inProgress, done.")]
    public TodoStatus? Status { get; init; }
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
