using TodoApp.Api.Contracts;

namespace TodoApp.Api.Services;

/// <summary>
/// Provides read-only access to persisted todo items.
/// </summary>
public interface ITodoReadService
{
    /// <summary>
    /// Retrieves all persisted todo items ordered by creation time descending, then ID descending.
    /// </summary>
    Task<TodoListResponse> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves persisted todo items matching the specified query parameters.
    /// </summary>
    Task<TodoListResponse> GetAllAsync(TodoQueryParameters query, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a single persisted todo item by its identifier, or <see langword="null"/> if not found.
    /// </summary>
    Task<TodoItemDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
}
