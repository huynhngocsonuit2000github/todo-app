using Microsoft.EntityFrameworkCore;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;

namespace TodoApp.Api.Services;

/// <summary>
/// EF Core-backed service for Subtask CRUD, completion updates, and progress calculation.
/// </summary>
public sealed class SubtaskService : ISubtaskService
{
    private readonly TodoDbContext _dbContext;

    public SubtaskService(TodoDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    public async Task<SubtaskListResponse?> GetByTodoIdAsync(int todoId, CancellationToken cancellationToken)
    {
        var todoExists = await _dbContext.Todos
            .AsNoTracking()
            .AnyAsync(t => t.Id == todoId, cancellationToken);

        if (!todoExists)
        {
            return null;
        }

        var items = await _dbContext.Subtasks
            .AsNoTracking()
            .Where(s => s.TodoId == todoId)
            .OrderBy(s => s.Id)
            .Select(s => new SubtaskItemDto(s.Id, s.TodoId, s.Title, s.IsCompleted))
            .ToListAsync(cancellationToken);

        var totalCount = items.Count;
        var completedCount = items.Count(s => s.IsCompleted);
        var completionPercentage = totalCount == 0
            ? 0
            : (int)Math.Round((double)completedCount * 100 / totalCount, MidpointRounding.AwayFromZero);

        return new SubtaskListResponse(items, totalCount, completedCount, completionPercentage);
    }

    public async Task<SubtaskItemDto?> CreateAsync(
        int todoId,
        CreateSubtaskRequest request,
        CancellationToken cancellationToken)
    {
        var todoExists = await _dbContext.Todos
            .AsNoTracking()
            .AnyAsync(t => t.Id == todoId, cancellationToken);

        if (!todoExists)
        {
            return null;
        }

        var subtask = new Subtask
        {
            TodoId = todoId,
            Title = request.Title.Trim(),
            IsCompleted = false
        };

        _dbContext.Subtasks.Add(subtask);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return new SubtaskItemDto(subtask.Id, subtask.TodoId, subtask.Title, subtask.IsCompleted);
    }

    public async Task<(bool TodoExists, SubtaskItemDto? Subtask)> UpdateAsync(
        int todoId,
        int subtaskId,
        UpdateSubtaskRequest request,
        CancellationToken cancellationToken)
    {
        var todoExists = await _dbContext.Todos
            .AsNoTracking()
            .AnyAsync(t => t.Id == todoId, cancellationToken);

        if (!todoExists)
        {
            return (false, null);
        }

        var subtask = await _dbContext.Subtasks
            .FirstOrDefaultAsync(s => s.Id == subtaskId && s.TodoId == todoId, cancellationToken);

        if (subtask is null)
        {
            return (true, null);
        }

        subtask.Title = request.Title.Trim();
        subtask.IsCompleted = request.IsCompleted!.Value;

        await _dbContext.SaveChangesAsync(cancellationToken);

        return (true, new SubtaskItemDto(subtask.Id, subtask.TodoId, subtask.Title, subtask.IsCompleted));
    }

    public async Task<(bool TodoExists, SubtaskItemDto? Subtask)> UpdateCompletionAsync(
        int todoId,
        int subtaskId,
        bool isCompleted,
        CancellationToken cancellationToken)
    {
        var todoExists = await _dbContext.Todos
            .AsNoTracking()
            .AnyAsync(t => t.Id == todoId, cancellationToken);

        if (!todoExists)
        {
            return (false, null);
        }

        var subtask = await _dbContext.Subtasks
            .FirstOrDefaultAsync(s => s.Id == subtaskId && s.TodoId == todoId, cancellationToken);

        if (subtask is null)
        {
            return (true, null);
        }

        // Completing all subtasks does not automatically complete the parent Todo.
        subtask.IsCompleted = isCompleted;
        await _dbContext.SaveChangesAsync(cancellationToken);

        return (true, new SubtaskItemDto(subtask.Id, subtask.TodoId, subtask.Title, subtask.IsCompleted));
    }

    public async Task<(bool TodoExists, bool SubtaskDeleted)> DeleteAsync(
        int todoId,
        int subtaskId,
        CancellationToken cancellationToken)
    {
        var todoExists = await _dbContext.Todos
            .AsNoTracking()
            .AnyAsync(t => t.Id == todoId, cancellationToken);

        if (!todoExists)
        {
            return (false, false);
        }

        var subtask = await _dbContext.Subtasks
            .FirstOrDefaultAsync(s => s.Id == subtaskId && s.TodoId == todoId, cancellationToken);

        if (subtask is null)
        {
            return (true, false);
        }

        _dbContext.Subtasks.Remove(subtask);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return (true, true);
    }
}
