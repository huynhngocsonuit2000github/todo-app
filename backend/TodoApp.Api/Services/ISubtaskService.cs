using TodoApp.Api.Contracts;

namespace TodoApp.Api.Services;

/// <summary>
/// Application service for managing subtasks belonging to a Todo item.
/// </summary>
public interface ISubtaskService
{
    Task<SubtaskListResponse?> GetByTodoIdAsync(int todoId, CancellationToken cancellationToken);

    Task<SubtaskItemDto?> CreateAsync(int todoId, CreateSubtaskRequest request, CancellationToken cancellationToken);

    Task<(bool TodoExists, SubtaskItemDto? Subtask)> UpdateAsync(
        int todoId,
        int subtaskId,
        UpdateSubtaskRequest request,
        CancellationToken cancellationToken);

    Task<(bool TodoExists, SubtaskItemDto? Subtask)> UpdateCompletionAsync(
        int todoId,
        int subtaskId,
        bool isCompleted,
        CancellationToken cancellationToken);

    Task<(bool TodoExists, bool SubtaskDeleted)> DeleteAsync(
        int todoId,
        int subtaskId,
        CancellationToken cancellationToken);
}
