using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TodoApp.Api.Configuration;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;

namespace TodoApp.Api.Controllers;

/// <summary>
/// Handles creation of new Todo items (<c>POST /api/todos</c>).
/// </summary>
[Authorize]
[ApiController]
[TodoValidationProblemFilter]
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
        [FromBody] CreateTodoRequest? request,
        CancellationToken cancellationToken)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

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
            return BadRequest(CreateValidationErrorFromModelState());
        }

        if (request.CategoryId.HasValue)
        {
            var categoryExists = await _dbContext.Categories
                .AnyAsync(c => c.Id == request.CategoryId.Value && c.UserId == userId, cancellationToken);
            if (!categoryExists)
            {
                return BadRequest(ApiValidationErrorResponse.Create(
                    new Dictionary<string, string[]>
                    {
                        ["categoryId"] = [$"Category {request.CategoryId.Value} was not found."]
                    },
                    Request?.Path.Value,
                    HttpContext?.TraceIdentifier));
            }
        }

        var createdAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var normalizedDeadline = TodoDeadlineConventions.NormalizeToUtc(request.Deadline);
        var priority = request.Priority ?? TodoPriority.Medium;
        var status = request.Status ?? TodoStatus.Todo;

        var todo = new Todo
        {
            Title = normalizedTitle,
            Description = normalizedDescription,
            IsCompleted = status == TodoStatus.Done,
            CreatedAt = createdAtUtc,
            Deadline = normalizedDeadline,
            Priority = priority,
            Status = status,
            CategoryId = request.CategoryId,
            UserId = userId
        };

        if (request.TagIds is { Count: > 0 })
        {
            if (request.TagIds.Any(id => id < TodoContractConstants.MinId))
            {
                return BadRequest(ApiValidationErrorResponse.Create(
                    new Dictionary<string, string[]>
                    {
                        ["tagIds"] = ["All tagIds must be positive integers."]
                    },
                    Request?.Path.Value,
                    HttpContext?.TraceIdentifier));
            }

            var distinctTagIds = request.TagIds.Distinct().ToList();
            var existingTagIds = await _dbContext.Tags
                .Where(tag => tag.UserId == userId && distinctTagIds.Contains(tag.Id))
                .Select(tag => tag.Id)
                .ToListAsync(cancellationToken);

            if (existingTagIds.Count != distinctTagIds.Count)
            {
                var missingIds = distinctTagIds.Except(existingTagIds);
                return BadRequest(ApiValidationErrorResponse.Create(
                    new Dictionary<string, string[]>
                    {
                        ["tagIds"] = [$"Tag(s) not found: {string.Join(", ", missingIds)}."]
                    },
                    Request?.Path.Value,
                    HttpContext?.TraceIdentifier));
            }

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
                .Where(c => c.Id == todo.CategoryId.Value && c.UserId == userId)
                .Select(c => new CategoryDto(c.Id, c.Name, c.Color))
                .FirstOrDefaultAsync(cancellationToken)
            : null;

        var tags = todo.TodoTags.Count > 0
            ? await _dbContext.TodoTags
                .AsNoTracking()
                .Where(tt => tt.TodoId == todo.Id && tt.Todo.UserId == userId && tt.Tag.UserId == userId)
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
            Tags: tags,
            Status: todo.Status);

        return Created(TodoApiRoutes.TodoById(todo.Id), response);
    }

    private ApiValidationErrorResponse CreateValidationErrorFromModelState()
    {
        var errors = ModelState
            .Where(entry => entry.Value?.Errors.Count > 0)
            .ToDictionary(
                entry => string.IsNullOrEmpty(entry.Key)
                    ? string.Empty
                    : char.ToLowerInvariant(entry.Key[0]) + entry.Key[1..],
                entry => entry.Value!.Errors.Select(e => e.ErrorMessage).ToArray());

        return ApiValidationErrorResponse.Create(
            errors,
            Request?.Path.Value,
            HttpContext?.TraceIdentifier);
    }
}
