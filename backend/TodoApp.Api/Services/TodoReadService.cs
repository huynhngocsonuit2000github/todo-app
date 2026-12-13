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
    private readonly TimeProvider _timeProvider;

    public TodoReadService(TodoDbContext dbContext, TimeProvider? timeProvider = null)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _timeProvider = timeProvider ?? TimeProvider.System;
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

        IQueryable<Todo> todosQuery = _dbContext.Todos
            .AsNoTracking()
            .Include(todo => todo.Category)
            .Include(todo => todo.TodoTags)
            .ThenInclude(tt => tt.Tag);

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

        todosQuery = query.Priority switch
        {
            TodoPriorityFilter.Low => todosQuery.Where(todo => todo.Priority == TodoPriority.Low),
            TodoPriorityFilter.Medium => todosQuery.Where(todo => todo.Priority == TodoPriority.Medium),
            TodoPriorityFilter.High => todosQuery.Where(todo => todo.Priority == TodoPriority.High),
            _ => todosQuery
        };

        if (query.CategoryId.HasValue)
        {
            todosQuery = todosQuery.Where(todo => todo.CategoryId == query.CategoryId.Value);
        }

        if (query.TagId.HasValue)
        {
            todosQuery = todosQuery.Where(todo => todo.TodoTags.Any(tt => tt.TagId == query.TagId.Value));
        }

        if (query.Deadline != TodoDeadlineFilter.All)
        {
            var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
            var startOfNextUtcDay = new DateTime(
                nowUtc.Year,
                nowUtc.Month,
                nowUtc.Day,
                0,
                0,
                0,
                DateTimeKind.Utc).AddDays(1);

            todosQuery = query.Deadline switch
            {
                TodoDeadlineFilter.Overdue => todosQuery.Where(todo =>
                    !todo.IsCompleted && todo.Deadline != null && todo.Deadline < nowUtc),
                TodoDeadlineFilter.DueToday => todosQuery.Where(todo =>
                    !todo.IsCompleted && todo.Deadline != null && todo.Deadline >= nowUtc && todo.Deadline < startOfNextUtcDay),
                TodoDeadlineFilter.Upcoming => todosQuery.Where(todo =>
                    !todo.IsCompleted && todo.Deadline != null && todo.Deadline >= startOfNextUtcDay),
                TodoDeadlineFilter.HasDeadline => todosQuery.Where(todo => todo.Deadline != null),
                TodoDeadlineFilter.None => todosQuery.Where(todo => todo.Deadline == null),
                _ => todosQuery
            };
        }

        if (query.DeadlineFrom.HasValue)
        {
            var fromUtc = TodoDeadlineConventions.NormalizeToUtc(query.DeadlineFrom.Value);
            todosQuery = todosQuery.Where(todo => todo.Deadline != null && todo.Deadline >= fromUtc);
        }

        if (query.DeadlineTo.HasValue)
        {
            var toUtc = TodoDeadlineConventions.NormalizeToUtc(query.DeadlineTo.Value);
            todosQuery = todosQuery.Where(todo => todo.Deadline != null && todo.Deadline <= toUtc);
        }

        var isAsc = query.SortDirection == SortDirection.Asc;
        IOrderedQueryable<Todo> orderedQuery = query.SortBy switch
        {
            TodoSortField.Priority => isAsc
                ? todosQuery.OrderBy(todo => todo.Priority)
                    .ThenByDescending(todo => todo.CreatedAt)
                    .ThenByDescending(todo => todo.Id)
                : todosQuery.OrderByDescending(todo => todo.Priority)
                    .ThenByDescending(todo => todo.CreatedAt)
                    .ThenByDescending(todo => todo.Id),
            TodoSortField.Deadline => isAsc
                ? todosQuery.OrderBy(todo => todo.Deadline == null)
                    .ThenBy(todo => todo.Deadline)
                    .ThenByDescending(todo => todo.CreatedAt)
                    .ThenByDescending(todo => todo.Id)
                : todosQuery.OrderBy(todo => todo.Deadline == null)
                    .ThenByDescending(todo => todo.Deadline)
                    .ThenByDescending(todo => todo.CreatedAt)
                    .ThenByDescending(todo => todo.Id),
            TodoSortField.Title => isAsc
                ? todosQuery.OrderBy(todo => todo.Title.ToLower())
                    .ThenBy(todo => todo.Title)
                    .ThenByDescending(todo => todo.CreatedAt)
                    .ThenByDescending(todo => todo.Id)
                : todosQuery.OrderByDescending(todo => todo.Title.ToLower())
                    .ThenByDescending(todo => todo.Title)
                    .ThenByDescending(todo => todo.CreatedAt)
                    .ThenByDescending(todo => todo.Id),
            TodoSortField.IsCompleted => isAsc
                ? todosQuery.OrderBy(todo => todo.IsCompleted)
                    .ThenByDescending(todo => todo.CreatedAt)
                    .ThenByDescending(todo => todo.Id)
                : todosQuery.OrderByDescending(todo => todo.IsCompleted)
                    .ThenByDescending(todo => todo.CreatedAt)
                    .ThenByDescending(todo => todo.Id),
            _ => isAsc
                ? todosQuery.OrderBy(todo => todo.CreatedAt)
                    .ThenByDescending(todo => todo.Id)
                : todosQuery.OrderByDescending(todo => todo.CreatedAt)
                    .ThenByDescending(todo => todo.Id)
        };

        var entities = await orderedQuery.ToListAsync(cancellationToken);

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
            .Include(todo => todo.Category)
            .Include(todo => todo.TodoTags)
            .ThenInclude(tt => tt.Tag)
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
            Deadline: TodoDeadlineConventions.NormalizeToUtc(todo.Deadline),
            Priority: todo.Priority,
            CategoryId: todo.CategoryId,
            Category: todo.Category is null ? null : new CategoryDto(todo.Category.Id, todo.Category.Name, todo.Category.Color),
            Tags: todo.TodoTags.Select(tt => new TagDto(tt.Tag.Id, tt.Tag.Name, tt.Tag.Color)).ToList());
    }
}
