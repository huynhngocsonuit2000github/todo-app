using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using TodoApp.Api.Configuration;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;

namespace TodoApp.Api.Controllers;

/// <summary>
/// Handles metadata updates for existing Todo items (<c>PUT /api/todos/{id}</c>).
/// </summary>
[Authorize]
[ApiController]
[TodoValidationProblemFilter]
public sealed class UpdateTodoController : ControllerBase
{
    private readonly TodoDbContext _dbContext;

    public UpdateTodoController(TodoDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    /// <summary>
    /// Updates a Todo item's editable metadata (<c>Title</c>, <c>Description</c>, and <c>Deadline</c>)
    /// while preserving its completion status and creation timestamp.
    /// </summary>
    [HttpPut(TodoApiRoutes.TodoByIdTemplate)]
    [ProducesResponseType(typeof(TodoItemDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiValidationErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<TodoItemDto>> Update(
        [FromRoute]
        [Range(TodoContractConstants.MinId, int.MaxValue, ErrorMessage = "Id must be a positive integer.")]
        int id,
        [FromBody] UpdateTodoRequest? request,
        CancellationToken cancellationToken)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        if (request is null)
        {
            return CreateProblemResult(
                ApiErrorResponse.InvalidRequest(
                    "Request body is required.",
                    Request.Path.Value,
                    HttpContext.TraceIdentifier));
        }

        var todo = await _dbContext.Todos
            .Include(item => item.TodoTags)
            .FirstOrDefaultAsync(item => item.Id == id && item.UserId == userId, cancellationToken);

        if (todo is null)
        {
            return CreateProblemResult(
                ApiErrorResponse.TodoNotFound(
                    id,
                    Request.Path.Value,
                    HttpContext.TraceIdentifier));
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

        // Preserve todo.CreatedAt; PUT updates editable metadata and optional workflow status.
        todo.Title = request.Title.Trim();
        todo.Description = request.Description?.Trim() ?? string.Empty;
        todo.Deadline = TodoDeadlineConventions.NormalizeToUtc(request.Deadline);
        if (request.Priority.HasValue)
        {
            todo.Priority = request.Priority.Value;
        }

        if (request.Status.HasValue)
        {
            todo.Status = request.Status.Value;
            todo.IsCompleted = request.Status.Value == TodoStatus.Done;
        }

        todo.CategoryId = request.CategoryId;

        if (request.TagIds is not null)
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

            var distinctTagIds = request.TagIds.Distinct().ToHashSet();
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

            todo.TodoTags.Clear();
            foreach (var tagId in existingTagIds)
            {
                todo.TodoTags.Add(new TodoTag { TodoId = todo.Id, TagId = tagId });
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        var updated = await _dbContext.Todos
            .AsNoTracking()
            .Include(item => item.Category)
            .Include(item => item.TodoTags)
            .ThenInclude(tt => tt.Tag)
            .FirstAsync(item => item.Id == todo.Id && item.UserId == userId, cancellationToken);

        return Ok(MapToDto(updated));
    }

    private static TodoItemDto MapToDto(Todo todo) =>
        new(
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

    private static ObjectResult CreateProblemResult(ApiErrorResponse error) =>
        new(error)
        {
            StatusCode = error.Status,
            ContentTypes = { "application/problem+json" }
        };
}

/// <summary>
/// Converts invalid <see cref="ActionExecutingContext.ModelState"/> entries into
/// RFC 7807 <see cref="ApiValidationErrorResponse"/> (or 415 <see cref="ApiErrorResponse"/>) payloads
/// before the framework's default <c>ModelStateInvalidFilter</c> runs.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
internal sealed class TodoValidationProblemFilterAttribute : ActionFilterAttribute
{
    public TodoValidationProblemFilterAttribute()
    {
        // Handle the contract before the framework's unsupported-content-type and invalid-model filters.
        Order = -4000;
    }

    public override void OnActionExecuting(ActionExecutingContext context)
    {
        if (context.ModelState.IsValid)
        {
            return;
        }

        var traceId = context.HttpContext.TraceIdentifier;
        var instance = context.HttpContext.Request.Path.Value;

        var hasUnsupportedContentType = context.ModelState.Values
            .SelectMany(entry => entry.Errors)
            .Any(error => string.Equals(
                error.Exception?.GetType().Name,
                "UnsupportedContentTypeException",
                StringComparison.Ordinal));

        if (hasUnsupportedContentType)
        {
            var mediaTypeError = ApiErrorResponse.UnsupportedMediaType(instance, traceId);
            context.Result = new ObjectResult(mediaTypeError)
            {
                StatusCode = mediaTypeError.Status,
                ContentTypes = { "application/problem+json" }
            };
            return;
        }

        var errors = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var (rawKey, entry) in context.ModelState)
        {
            if (entry.Errors.Count == 0)
            {
                continue;
            }

            var normalizedKey = NormalizeFieldKey(rawKey);
            if (!errors.TryGetValue(normalizedKey, out var messages))
            {
                messages = new List<string>();
                errors[normalizedKey] = messages;
            }

            foreach (var modelError in entry.Errors)
            {
                var message = !string.IsNullOrWhiteSpace(modelError.ErrorMessage)
                    ? modelError.ErrorMessage
                    : "The provided value is invalid.";

                if (!messages.Contains(message, StringComparer.Ordinal))
                {
                    messages.Add(message);
                }
            }
        }

        var readonlyErrors = errors.ToDictionary(
            pair => pair.Key,
            pair => pair.Value.ToArray(),
            StringComparer.Ordinal);

        var response = ApiValidationErrorResponse.Create(readonlyErrors, instance, traceId);
        context.Result = new ObjectResult(response)
        {
            StatusCode = response.Status,
            ContentTypes = { "application/problem+json" }
        };
    }

    private static string NormalizeFieldKey(string rawKey)
    {
        if (string.IsNullOrWhiteSpace(rawKey) || rawKey == "$")
        {
            return "request";
        }

        return rawKey.StartsWith("$.", StringComparison.Ordinal)
            ? rawKey[2..]
            : rawKey;
    }
}
