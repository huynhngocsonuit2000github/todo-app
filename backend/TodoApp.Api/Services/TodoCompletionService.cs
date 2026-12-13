using Microsoft.EntityFrameworkCore;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;

namespace TodoApp.Api.Services;

/// <summary>
/// Entity Framework Core implementation of <see cref="ITodoCompletionService"/> for persisting todo completion updates.
/// </summary>
public sealed class TodoCompletionService : ITodoCompletionService
{
    private readonly TodoDbContext _dbContext;

    public TodoCompletionService(TodoDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    /// <inheritdoc />
    public async Task<TodoItemDto?> UpdateCompletionAsync(
        int id,
        bool isCompleted,
        CancellationToken cancellationToken = default)
    {
        if (id < TodoContractConstants.MinId)
        {
            return null;
        }

        var entity = await _dbContext.Todos
            .SingleOrDefaultAsync(todo => todo.Id == id, cancellationToken);

        if (entity is null)
        {
            return null;
        }

        if (entity.IsCompleted != isCompleted)
        {
            entity.IsCompleted = isCompleted;
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        return MapToDto(entity);
    }

    private static TodoItemDto MapToDto(Todo todo)
    {
        return new TodoItemDto(
            Id: todo.Id,
            Title: todo.Title,
            Description: todo.Description,
            IsCompleted: todo.IsCompleted,
            CreatedAt: TodoDeadlineConventions.NormalizeToUtc(todo.CreatedAt),
            Deadline: TodoDeadlineConventions.NormalizeToUtc(todo.Deadline),
            Priority: todo.Priority);
    }
}
