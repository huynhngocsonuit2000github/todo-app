using TodoApp.Api.Contracts;

namespace TodoApp.Api.Services;

/// <summary>
/// Provides mutation operations for updating a persisted todo item's completion state.
/// </summary>
public interface ITodoCompletionService
{
    /// <summary>
    /// Updates <c>IsCompleted</c> for the todo item identified by <paramref name="id"/> owned by <paramref name="userId"/>
    /// and persists the change, returning the updated <see cref="TodoItemDto"/> or <see langword="null"/> if no matching todo exists.
    /// </summary>
    Task<TodoItemDto?> UpdateCompletionAsync(
        string userId,
        int id,
        bool isCompleted,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates <c>Status</c> (and keeps <c>IsCompleted</c> synchronized) for the todo item identified by <paramref name="id"/>
    /// owned by <paramref name="userId"/>, returning the updated <see cref="TodoItemDto"/> or <see langword="null"/> if no matching todo exists.
    /// </summary>
    Task<TodoItemDto?> UpdateStatusAsync(
        string userId,
        int id,
        TodoStatus status,
        CancellationToken cancellationToken = default);
}
