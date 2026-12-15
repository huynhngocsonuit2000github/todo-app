using TodoApp.Api.Contracts;

namespace TodoApp.Api.Services;

/// <summary>
/// Provides read-only access to persisted todo items.
/// </summary>
public interface ITodoReadService
{
    /// <summary>
    /// Retrieves all persisted todo items owned by <paramref name="userId"/> ordered by creation time descending, then ID descending.
    /// </summary>
    Task<TodoListResponse> GetAllAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves persisted todo items owned by <paramref name="userId"/> matching the specified query parameters.
    /// </summary>
    Task<TodoListResponse> GetAllAsync(string userId, TodoQueryParameters query, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a single persisted todo item owned by <paramref name="userId"/> by its identifier, or <see langword="null"/> if not found.
    /// </summary>
    Task<TodoItemDto?> GetByIdAsync(string userId, int id, CancellationToken cancellationToken = default);
}
