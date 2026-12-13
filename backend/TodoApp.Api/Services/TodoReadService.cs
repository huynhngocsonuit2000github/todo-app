using Microsoft.EntityFrameworkCore;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;

namespace TodoApp.Api.Services;

/// <summary>
/// Entity Framework Core implementation of <see cref="ITodoReadService"/> for querying persisted todos.
/// </summary>
public sealed class TodoReadService : ITodoReadService
{
    private readonly TodoDbContext _dbContext;

    public TodoReadService(TodoDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    /// <inheritdoc />
    public Task<TodoListResponse> GetAllAsync(CancellationToken cancellationToken = default)
    {
        return GetAllAsync(new TodoQueryParameters(), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<TodoListResponse> GetAllAsync(TodoQueryParameters query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        IQueryable<Todo> todosQuery = _dbContext.Todos.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var normalizedSearch = query.Search.Trim().ToLowerInvariant();
            todosQuery = todosQuery.Where(todo => todo.Title.ToLower().Contains(normalizedSearch));
        }

        todosQuery = query.Status switch
        {
            TodoCompletionFilter.Active => todosQuery.Where(todo => !todo.IsCompleted),
            TodoCompletionFilter.Completed => todosQuery.Where(todo => todo.IsCompleted),
            _ => todosQuery
        };

        var entities = await todosQuery
            .OrderByDescending(todo => todo.CreatedAt)
            .ThenByDescending(todo => todo.Id)
            .ToListAsync(cancellationToken);

        var items = entities
            .Select(MapToDto)
            .ToList();

        return new TodoListResponse(items, items.Count);
    }

    /// <inheritdoc />
    public async Task<TodoItemDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        if (id < TodoContractConstants.MinId)
        {
            return null;
        }

        var entity = await _dbContext.Todos
            .AsNoTracking()
            .SingleOrDefaultAsync(todo => todo.Id == id, cancellationToken);

        return entity is null ? null : MapToDto(entity);
    }

    private static TodoItemDto MapToDto(Todo todo)
    {
        return new TodoItemDto(
            Id: todo.Id,
            Title: todo.Title,
            Description: todo.Description,
            IsCompleted: todo.IsCompleted,
            CreatedAt: TodoDeadlineConventions.NormalizeToUtc(todo.CreatedAt),
            Deadline: TodoDeadlineConventions.NormalizeToUtc(todo.Deadline));
    }
}
