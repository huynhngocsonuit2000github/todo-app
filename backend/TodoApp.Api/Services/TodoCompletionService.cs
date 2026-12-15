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
        string userId,
        int id,
        bool isCompleted,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        if (id < TodoContractConstants.MinId)
        {
            return null;
        }

        var entity = await _dbContext.Todos
            .Include(todo => todo.Category)
            .Include(todo => todo.TodoTags)
            .ThenInclude(tt => tt.Tag)
            .SingleOrDefaultAsync(todo => todo.Id == id && todo.UserId == userId, cancellationToken);

        if (entity is null)
        {
            return null;
        }

        var nextStatus = isCompleted
            ? TodoStatus.Done
            : (entity.Status == TodoStatus.Done ? TodoStatus.Todo : entity.Status);

        if (entity.IsCompleted != isCompleted || entity.Status != nextStatus)
        {
            entity.IsCompleted = isCompleted;
            entity.Status = nextStatus;
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        return MapToDto(entity);
    }

    /// <inheritdoc />
    public async Task<TodoItemDto?> UpdateStatusAsync(
        string userId,
        int id,
        TodoStatus status,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        if (id < TodoContractConstants.MinId)
        {
            return null;
        }

        var entity = await _dbContext.Todos
            .Include(todo => todo.Category)
            .Include(todo => todo.TodoTags)
            .ThenInclude(tt => tt.Tag)
            .SingleOrDefaultAsync(todo => todo.Id == id && todo.UserId == userId, cancellationToken);

        if (entity is null)
        {
            return null;
        }

        var nextIsCompleted = status == TodoStatus.Done;
        if (entity.Status != status || entity.IsCompleted != nextIsCompleted)
        {
            entity.Status = status;
            entity.IsCompleted = nextIsCompleted;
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
            Priority: todo.Priority,
            CategoryId: todo.CategoryId,
            Category: todo.Category is null ? null : new CategoryDto(todo.Category.Id, todo.Category.Name, todo.Category.Color),
            Tags: todo.TodoTags.Select(tt => new TagDto(tt.Tag.Id, tt.Tag.Name, tt.Tag.Color)).ToList(),
            Status: todo.Status);
    }
}
