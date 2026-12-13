using TodoApp.Api.Contracts;

namespace TodoApp.Api.Services;

/// <summary>
/// Computes aggregate statistics for persisted todo items.
/// </summary>
public interface ITodoStatisticsService
{
    /// <summary>
    /// Computes global total, completed, remaining (active), and deadline-based counts for persisted todos.
    /// </summary>
    Task<TodoStatisticsDto> GetStatisticsAsync(CancellationToken cancellationToken = default);
}
