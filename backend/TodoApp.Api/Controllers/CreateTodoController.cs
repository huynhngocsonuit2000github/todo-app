using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;

namespace TodoApp.Api.Controllers;

/// <summary>
/// Handles creation of new Todo items (<c>POST /api/todos</c>).
/// </summary>
[ApiController]
[Route(TodoApiRoutes.Todos)]
public sealed class CreateTodoController : ControllerBase
{
    private readonly TodoDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public CreateTodoController(TodoDbContext dbContext, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Creates and persists a new Todo item with title validation and optional UTC deadline.
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(TodoItemDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<TodoItemDto>> CreateAsync(
        [FromBody] CreateTodoRequest request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            ModelState.AddModelError(string.Empty, "Request body is required.");
            return ValidationProblem(ModelState);
        }

        var normalizedTitle = request.Title?.Trim() ?? string.Empty;
        if (normalizedTitle.Length < TodoContractConstants.TitleMinLength)
        {
            ModelState.AddModelError(nameof(CreateTodoRequest.Title), "Title is required.");
        }
        else if (normalizedTitle.Length > TodoContractConstants.TitleMaxLength)
        {
            ModelState.AddModelError(
                nameof(CreateTodoRequest.Title),
                $"Title must be between {TodoContractConstants.TitleMinLength} and {TodoContractConstants.TitleMaxLength} characters.");
        }

        var normalizedDescription = request.Description?.Trim() ?? string.Empty;
        if (normalizedDescription.Length > TodoContractConstants.DescriptionMaxLength)
        {
            ModelState.AddModelError(
                nameof(CreateTodoRequest.Description),
                $"Description must not exceed {TodoContractConstants.DescriptionMaxLength} characters.");
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        if (request.CategoryId.HasValue)
        {
            var categoryExists = await _dbContext.Categories
                .AnyAsync(c => c.Id == request.CategoryId.Value, cancellationToken);
            if (!categoryExists)
            {
                ModelState.AddModelError(
                    nameof(request.CategoryId),
                    $"Category {request.CategoryId.Value} was not found.");
                return ValidationProblem(ModelState);
            }
        }

        var createdAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var normalizedDeadline = TodoDeadlineConventions.NormalizeToUtc(request.Deadline);
        var priority = request.Priority ?? TodoPriority.Medium;

        var todo = new Todo
        {
            Title = normalizedTitle,
            Description = normalizedDescription,
            IsCompleted = false,
            CreatedAt = createdAtUtc,
            Deadline = normalizedDeadline,
            Priority = priority,
            CategoryId = request.CategoryId
        };

        if (request.TagIds is { Count: > 0 })
        {
            var distinctTagIds = request.TagIds.Distinct().ToList();
            var existingTagIds = await _dbContext.Tags
                .Where(tag => distinctTagIds.Contains(tag.Id))
                .Select(tag => tag.Id)
                .ToListAsync(cancellationToken);

            foreach (var tagId in existingTagIds)
            {
                todo.TodoTags.Add(new TodoTag { TagId = tagId });
            }
        }

        _dbContext.Todos.Add(todo);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var category = todo.CategoryId.HasValue
            ? await _dbContext.Categories
                .AsNoTracking()
                .Where(c => c.Id == todo.CategoryId.Value)
                .Select(c => new CategoryDto(c.Id, c.Name, c.Color))
                .FirstOrDefaultAsync(cancellationToken)
            : null;

        var tags = todo.TodoTags.Count > 0
            ? await _dbContext.TodoTags
                .AsNoTracking()
                .Where(tt => tt.TodoId == todo.Id)
                .Select(tt => new TagDto(tt.Tag.Id, tt.Tag.Name, tt.Tag.Color))
                .ToListAsync(cancellationToken)
            : new List<TagDto>();

        var response = new TodoItemDto(
            Id: todo.Id,
            Title: todo.Title,
            Description: todo.Description,
            IsCompleted: todo.IsCompleted,
            CreatedAt: TodoDeadlineConventions.NormalizeToUtc(todo.CreatedAt),
            Deadline: TodoDeadlineConventions.NormalizeToUtc(todo.Deadline),
            Priority: todo.Priority,
            CategoryId: todo.CategoryId,
            Category: category,
            Tags: tags);

        return Created(TodoApiRoutes.TodoById(todo.Id), response);
    }
}
