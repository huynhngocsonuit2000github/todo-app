using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;

namespace TodoApp.Api.Contracts;

/// <summary>
/// Completion status filter values accepted by <c>GET /api/todos</c>.
/// </summary>
public enum TodoCompletionFilter
{
    All = 0,
    Active = 1,
    Completed = 2
}

/// <summary>
/// Priority filter values accepted by <c>GET /api/todos</c>.
/// </summary>
public enum TodoPriorityFilter
{
    All = 0,
    Low = 1,
    Medium = 2,
    High = 3
}

/// <summary>
/// Deadline classification filter values accepted by <c>GET /api/todos</c>.
/// </summary>
public enum TodoDeadlineFilter
{
    All = 0,
    Overdue = 1,
    DueToday = 2,
    Upcoming = 3,
    HasDeadline = 4,
    None = 5
}

/// <summary>
/// Sortable fields accepted by <c>GET /api/todos</c>.
/// </summary>
public enum TodoSortField
{
    CreatedAt = 0,
    Deadline = 1,
    Title = 2,
    IsCompleted = 3,
    Priority = 4
}

/// <summary>
/// Sort ordering direction accepted by <c>GET /api/todos</c>.
/// </summary>
public enum SortDirection
{
    Asc = 0,
    Desc = 1
}

/// <summary>
/// Query string parameters supported by <c>GET /api/todos</c> for search, filtering, and sorting.
/// </summary>
public sealed record TodoQueryParameters : IValidatableObject
{
    [StringLength(
        TodoContractConstants.SearchMaxLength,
        ErrorMessage = "Search query must not exceed 200 characters.")]
    public string? Search { get; init; }

    [EnumDataType(
        typeof(TodoCompletionFilter),
        ErrorMessage = "Status must be one of: all, active, completed.")]
    public TodoCompletionFilter Status { get; init; } = TodoCompletionFilter.All;

    [EnumDataType(
        typeof(TodoPriorityFilter),
        ErrorMessage = "Priority must be one of: all, low, medium, high.")]
    public TodoPriorityFilter Priority { get; init; } = TodoPriorityFilter.All;

    [EnumDataType(
        typeof(TodoDeadlineFilter),
        ErrorMessage = "Deadline must be one of: all, overdue, dueToday, upcoming, hasDeadline, none.")]
    public TodoDeadlineFilter Deadline { get; init; } = TodoDeadlineFilter.All;

    [ModelBinder(BinderType = typeof(UtcDateTimeModelBinder))]
    public DateTime? DeadlineFrom { get; init; }

    [ModelBinder(BinderType = typeof(UtcDateTimeModelBinder))]
    public DateTime? DeadlineTo { get; init; }

    [EnumDataType(
        typeof(TodoSortField),
        ErrorMessage = "SortBy must be one of: createdAt, deadline, title, isCompleted, priority.")]
    public TodoSortField SortBy { get; init; } = TodoSortField.CreatedAt;

    [EnumDataType(
        typeof(SortDirection),
        ErrorMessage = "SortDirection must be one of: asc, desc.")]
    public SortDirection SortDirection { get; init; } = SortDirection.Desc;

    [Range(
        TodoContractConstants.MinId,
        int.MaxValue,
        ErrorMessage = "CategoryId must be a positive integer.")]
    public int? CategoryId { get; init; }

    [Range(
        TodoContractConstants.MinId,
        int.MaxValue,
        ErrorMessage = "TagId must be a positive integer.")]
    public int? TagId { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (DeadlineFrom.HasValue && DeadlineFrom.Value.Kind == DateTimeKind.Unspecified)
        {
            yield return new ValidationResult(
                TodoDeadlineConventions.InvalidTimestampMessage,
                new[] { nameof(DeadlineFrom) });
        }

        if (DeadlineTo.HasValue && DeadlineTo.Value.Kind == DateTimeKind.Unspecified)
        {
            yield return new ValidationResult(
                TodoDeadlineConventions.InvalidTimestampMessage,
                new[] { nameof(DeadlineTo) });
        }

        if (DeadlineFrom.HasValue
            && DeadlineTo.HasValue
            && DeadlineFrom.Value.Kind != DateTimeKind.Unspecified
            && DeadlineTo.Value.Kind != DateTimeKind.Unspecified)
        {
            var fromUtc = TodoDeadlineConventions.NormalizeToUtc(DeadlineFrom.Value);
            var toUtc = TodoDeadlineConventions.NormalizeToUtc(DeadlineTo.Value);

            if (fromUtc > toUtc)
            {
                yield return new ValidationResult(
                    "DeadlineFrom must be less than or equal to DeadlineTo.",
                    new[] { nameof(DeadlineFrom), nameof(DeadlineTo) });
            }
        }
    }
}
