using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TodoApp.Api.Configuration;
using TodoApp.Api.Contracts;
using TodoApp.Api.Services;

namespace TodoApp.Api.Controllers;

/// <summary>
/// Exposes the REST endpoint for updating a persisted todo item's completion state.
/// </summary>
[Authorize]
[ApiController]
[Route("api/todos")]
public sealed class TodoCompletionController : ControllerBase
{
    private const string ProblemJsonMediaType = "application/problem+json";

    private readonly ITodoCompletionService _todoCompletionService;

    public TodoCompletionController(ITodoCompletionService todoCompletionService)
    {
        _todoCompletionService = todoCompletionService ?? throw new ArgumentNullException(nameof(todoCompletionService));
    }

    /// <summary>
    /// Explicitly sets <c>isCompleted</c> on the specified todo item without modifying other fields.
    /// </summary>
    [HttpPatch("{id}/completion")]
    [ProducesResponseType(typeof(TodoItemDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiValidationErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<TodoItemDto>> UpdateCompletion(
        [FromRoute] int id,
        [FromBody] UpdateTodoCompletionRequest request,
        CancellationToken cancellationToken)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var instance = HttpContext?.Request.Path.Value;
        var traceId = Activity.Current?.Id ?? HttpContext?.TraceIdentifier;

        if (id < TodoContractConstants.MinId)
        {
            var validationError = ApiValidationErrorResponse.Create(
                new Dictionary<string, string[]>
                {
                    ["id"] = new[] { "Id must be a positive integer." }
                },
                instance: instance,
                traceId: traceId);

            return CreateProblemResult(validationError, StatusCodes.Status400BadRequest);
        }

        if (request is null || !request.IsCompleted.HasValue)
        {
            var validationError = ApiValidationErrorResponse.Create(
                new Dictionary<string, string[]>
                {
                    ["isCompleted"] = new[] { "IsCompleted is required." }
                },
                instance: instance,
                traceId: traceId);

            return CreateProblemResult(validationError, StatusCodes.Status400BadRequest);
        }

        var updatedTodo = await _todoCompletionService.UpdateCompletionAsync(
            userId,
            id,
            request.IsCompleted.Value,
            cancellationToken);

        if (updatedTodo is null)
        {
            var notFoundError = ApiErrorResponse.TodoNotFound(
                id,
                instance: instance ?? TodoApiRoutes.TodoCompletion(id),
                traceId: traceId);

            return CreateProblemResult(notFoundError, StatusCodes.Status404NotFound);
        }

        return Ok(updatedTodo);
    }

    /// <summary>
    /// Explicitly sets <c>status</c> on the specified todo item and synchronizes <c>isCompleted</c>.
    /// </summary>
    [HttpPatch("{id}/status")]
    [ProducesResponseType(typeof(TodoItemDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiValidationErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<TodoItemDto>> UpdateStatus(
        [FromRoute] int id,
        [FromBody] UpdateTodoStatusRequest request,
        CancellationToken cancellationToken)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var instance = HttpContext?.Request.Path.Value;
        var traceId = Activity.Current?.Id ?? HttpContext?.TraceIdentifier;

        if (id < TodoContractConstants.MinId)
        {
            var validationError = ApiValidationErrorResponse.Create(
                new Dictionary<string, string[]>
                {
                    ["id"] = new[] { "Id must be a positive integer." }
                },
                instance: instance,
                traceId: traceId);

            return CreateProblemResult(validationError, StatusCodes.Status400BadRequest);
        }

        if (request is null || !request.Status.HasValue)
        {
            var validationError = ApiValidationErrorResponse.Create(
                new Dictionary<string, string[]>
                {
                    ["status"] = new[] { "Status is required." }
                },
                instance: instance,
                traceId: traceId);

            return CreateProblemResult(validationError, StatusCodes.Status400BadRequest);
        }

        var updatedTodo = await _todoCompletionService.UpdateStatusAsync(
            userId,
            id,
            request.Status.Value,
            cancellationToken);

        if (updatedTodo is null)
        {
            var notFoundError = ApiErrorResponse.TodoNotFound(
                id,
                instance: instance ?? TodoApiRoutes.TodoStatus(id),
                traceId: traceId);

            return CreateProblemResult(notFoundError, StatusCodes.Status404NotFound);
        }

        return Ok(updatedTodo);
    }

    private static ObjectResult CreateProblemResult(ApiErrorResponse error, int statusCode)
    {
        var result = new ObjectResult(error)
        {
            StatusCode = statusCode
        };
        result.ContentTypes.Add(ProblemJsonMediaType);
        return result;
    }
}
