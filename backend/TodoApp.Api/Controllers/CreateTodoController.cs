using Microsoft.AspNetCore.Mvc;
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
            Priority = priority
        };

        _dbContext.Todos.Add(todo);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var response = new TodoItemDto(
            Id: todo.Id,
            Title: todo.Title,
            Description: todo.Description,
            IsCompleted: todo.IsCompleted,
            CreatedAt: TodoDeadlineConventions.NormalizeToUtc(todo.CreatedAt),
            Deadline: TodoDeadlineConventions.NormalizeToUtc(todo.Deadline),
            Priority: todo.Priority);

        return Created(TodoApiRoutes.TodoById(todo.Id), response);
    }
}
