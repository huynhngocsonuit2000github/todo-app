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
    public Task<TodoListResponse> GetAllAsync(string userId, CancellationToken cancellationToken = default)
    {
        return GetAllAsync(userId, new TodoQueryParameters(), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<TodoListResponse> GetAllAsync(string userId, TodoQueryParameters query, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentNullException.ThrowIfNull(query);

        IQueryable<Todo> todosQuery = _dbContext.Todos
            .AsNoTracking()
            .Where(todo => todo.UserId == userId)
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

        if (query.Deadline == TodoDeadlineFilter.None)
        {
            todosQuery = todosQuery.Where(todo => todo.Deadline == null);
        }
        else if (query.Deadline != TodoDeadlineFilter.All)
        {
            todosQuery = todosQuery.Where(todo => todo.Deadline != null);
        }

        if (query.DeadlineFrom.HasValue || query.DeadlineTo.HasValue)
        {
            todosQuery = todosQuery.Where(todo => todo.Deadline != null);
        }

        var entities = await todosQuery.ToListAsync(cancellationToken);

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var deadlineFromUtc = TodoDeadlineConventions.NormalizeToUtc(query.DeadlineFrom);
        var deadlineToUtc = TodoDeadlineConventions.NormalizeToUtc(query.DeadlineTo);

        IEnumerable<Todo> filtered = entities;

        if (query.Deadline is TodoDeadlineFilter.Overdue or TodoDeadlineFilter.DueToday or TodoDeadlineFilter.Upcoming)
        {
            var expectedStatus = query.Deadline switch
            {
                TodoDeadlineFilter.Overdue => TodoDeadlineStatus.Overdue,
                TodoDeadlineFilter.DueToday => TodoDeadlineStatus.DueToday,
                TodoDeadlineFilter.Upcoming => TodoDeadlineStatus.Upcoming,
                _ => TodoDeadlineStatus.None
            };

            filtered = filtered.Where(todo =>
                TodoDeadlineConventions.ComputeDeadlineStatus(todo.Deadline, todo.IsCompleted, nowUtc) == expectedStatus);
        }

        if (deadlineFromUtc.HasValue)
        {
            var from = deadlineFromUtc.Value;
            filtered = filtered.Where(todo =>
                todo.Deadline.HasValue && TodoDeadlineConventions.NormalizeToUtc(todo.Deadline.Value) >= from);
        }

        if (deadlineToUtc.HasValue)
        {
            var to = deadlineToUtc.Value;
            filtered = filtered.Where(todo =>
                todo.Deadline.HasValue && TodoDeadlineConventions.NormalizeToUtc(todo.Deadline.Value) <= to);
        }

        var sorted = ApplySorting(filtered, query.SortBy, query.SortDirection);

        var items = sorted
            .Select(MapToDto)
            .ToList();

        return new TodoListResponse(items, items.Count);
    }

    /// <inheritdoc />
    public async Task<TodoItemDto?> GetByIdAsync(string userId, int id, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        if (id < TodoContractConstants.MinId)
        {
            return null;
        }

        var entity = await _dbContext.Todos
            .AsNoTracking()
            .Include(todo => todo.Category)
            .Include(todo => todo.TodoTags)
            .ThenInclude(tt => tt.Tag)
            .SingleOrDefaultAsync(todo => todo.Id == id && todo.UserId == userId, cancellationToken);

        return entity is null ? null : MapToDto(entity);
    }

    private static IEnumerable<Todo> ApplySorting(
        IEnumerable<Todo> todos,
        TodoSortField sortBy,
        SortDirection sortDirection)
    {
        var ascending = sortDirection == SortDirection.Asc;

        return sortBy switch
        {
            TodoSortField.Priority => ascending
                ? todos
                    .OrderBy(todo => todo.Priority)
                    .ThenByDescending(todo => TodoDeadlineConventions.NormalizeToUtc(todo.CreatedAt))
                    .ThenByDescending(todo => todo.Id)
                : todos
                    .OrderByDescending(todo => todo.Priority)
                    .ThenByDescending(todo => TodoDeadlineConventions.NormalizeToUtc(todo.CreatedAt))
                    .ThenByDescending(todo => todo.Id),

            TodoSortField.Deadline => ascending
                ? todos
                    .OrderBy(todo => todo.Deadline.HasValue ? 0 : 1)
                    .ThenBy(todo => todo.Deadline.HasValue ? TodoDeadlineConventions.NormalizeToUtc(todo.Deadline.Value) : DateTime.MaxValue)
                    .ThenByDescending(todo => TodoDeadlineConventions.NormalizeToUtc(todo.CreatedAt))
                    .ThenByDescending(todo => todo.Id)
                : todos
                    .OrderBy(todo => todo.Deadline.HasValue ? 0 : 1)
                    .ThenByDescending(todo => todo.Deadline.HasValue ? TodoDeadlineConventions.NormalizeToUtc(todo.Deadline.Value) : DateTime.MinValue)
                    .ThenByDescending(todo => TodoDeadlineConventions.NormalizeToUtc(todo.CreatedAt))
                    .ThenByDescending(todo => todo.Id),

            TodoSortField.Title => ascending
                ? todos
                    .OrderBy(todo => todo.Title, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(todo => todo.Title, StringComparer.Ordinal)
                    .ThenByDescending(todo => TodoDeadlineConventions.NormalizeToUtc(todo.CreatedAt))
                    .ThenByDescending(todo => todo.Id)
                : todos
                    .OrderByDescending(todo => todo.Title, StringComparer.OrdinalIgnoreCase)
                    .ThenByDescending(todo => todo.Title, StringComparer.Ordinal)
                    .ThenByDescending(todo => TodoDeadlineConventions.NormalizeToUtc(todo.CreatedAt))
                    .ThenByDescending(todo => todo.Id),

            TodoSortField.IsCompleted => ascending
                ? todos
                    .OrderBy(todo => todo.IsCompleted)
                    .ThenByDescending(todo => TodoDeadlineConventions.NormalizeToUtc(todo.CreatedAt))
                    .ThenByDescending(todo => todo.Id)
                : todos
                    .OrderByDescending(todo => todo.IsCompleted)
                    .ThenByDescending(todo => TodoDeadlineConventions.NormalizeToUtc(todo.CreatedAt))
                    .ThenByDescending(todo => todo.Id),

            _ => ascending
                ? todos
                    .OrderBy(todo => TodoDeadlineConventions.NormalizeToUtc(todo.CreatedAt))
                    .ThenByDescending(todo => todo.Id)
                : todos
                    .OrderByDescending(todo => TodoDeadlineConventions.NormalizeToUtc(todo.CreatedAt))
                    .ThenByDescending(todo => todo.Id)
        };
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
