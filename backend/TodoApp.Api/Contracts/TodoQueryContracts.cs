using System.ComponentModel.DataAnnotations;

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
    IsCompleted = 3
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

    public TodoCompletionFilter Status { get; init; } = TodoCompletionFilter.All;

    public TodoDeadlineFilter Deadline { get; init; } = TodoDeadlineFilter.All;

    public DateTime? DeadlineFrom { get; init; }

    public DateTime? DeadlineTo { get; init; }

    public TodoSortField SortBy { get; init; } = TodoSortField.CreatedAt;

    public SortDirection SortDirection { get; init; } = SortDirection.Desc;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (DeadlineFrom.HasValue && DeadlineTo.HasValue)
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
