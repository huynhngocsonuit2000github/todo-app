using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TodoApp.Api.Configuration;
using TodoApp.Api.Contracts;
using TodoApp.Api.Services;

namespace TodoApp.Api.Controllers;

/// <summary>
/// Exposes REST endpoints for managing subtasks of a persisted todo item.
/// </summary>
[Authorize]
[ApiController]
[TodoValidationProblemFilter]
[Route("api/todos/{todoId:int}/subtasks")]
public sealed class SubtasksController : ControllerBase
{
    private const string ProblemJsonMediaType = "application/problem+json";

    private readonly ISubtaskService _subtaskService;

    public SubtasksController(ISubtaskService subtaskService)
    {
        _subtaskService = subtaskService ?? throw new ArgumentNullException(nameof(subtaskService));
    }

    [HttpGet]
    [ProducesResponseType(typeof(SubtaskListResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiValidationErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SubtaskListResponse>> GetAll(
        [FromRoute] int todoId,
        CancellationToken cancellationToken)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        if (todoId < TodoContractConstants.MinId)
        {
            return CreateIdValidationError("todoId", "TodoId must be a positive integer.");
        }

        var response = await _subtaskService.GetByTodoIdAsync(userId, todoId, cancellationToken);
        if (response is null)
        {
            return CreateTodoNotFound(todoId);
        }

        return Ok(response);
    }

    [HttpPost]
    [ProducesResponseType(typeof(SubtaskItemDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiValidationErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<SubtaskItemDto>> Create(
        [FromRoute] int todoId,
        [FromBody] CreateSubtaskRequest? request,
        CancellationToken cancellationToken)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        if (todoId < TodoContractConstants.MinId)
        {
            return CreateIdValidationError("todoId", "TodoId must be a positive integer.");
        }

        if (request is null)
        {
            return CreateInvalidRequest("Request body is required.");
        }

        var created = await _subtaskService.CreateAsync(userId, todoId, request, cancellationToken);
        if (created is null)
        {
            return CreateTodoNotFound(todoId);
        }

        return Created($"/api/todos/{todoId}/subtasks/{created.Id}", created);
    }

    [HttpPut("{subtaskId:int}")]
    [ProducesResponseType(typeof(SubtaskItemDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiValidationErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<SubtaskItemDto>> Update(
        [FromRoute] int todoId,
        [FromRoute] int subtaskId,
        [FromBody] UpdateSubtaskRequest? request,
        CancellationToken cancellationToken)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        if (todoId < TodoContractConstants.MinId)
        {
            return CreateIdValidationError("todoId", "TodoId must be a positive integer.");
        }

        if (subtaskId < TodoContractConstants.MinId)
        {
            return CreateIdValidationError("subtaskId", "SubtaskId must be a positive integer.");
        }

        if (request is null)
        {
            return CreateInvalidRequest("Request body is required.");
        }

        var (todoExists, updated) = await _subtaskService.UpdateAsync(userId, todoId, subtaskId, request, cancellationToken);
        if (!todoExists)
        {
            return CreateTodoNotFound(todoId);
        }

        if (updated is null)
        {
            return CreateSubtaskNotFound(todoId, subtaskId);
        }

        return Ok(updated);
    }

    [HttpPatch("{subtaskId:int}/completion")]
    [ProducesResponseType(typeof(SubtaskItemDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiValidationErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<SubtaskItemDto>> UpdateCompletion(
        [FromRoute] int todoId,
        [FromRoute] int subtaskId,
        [FromBody] UpdateSubtaskCompletionRequest? request,
        CancellationToken cancellationToken)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        if (todoId < TodoContractConstants.MinId)
        {
            return CreateIdValidationError("todoId", "TodoId must be a positive integer.");
        }

        if (subtaskId < TodoContractConstants.MinId)
        {
            return CreateIdValidationError("subtaskId", "SubtaskId must be a positive integer.");
        }

        if (request is null)
        {
            return CreateInvalidRequest("Request body is required.");
        }

        if (request.IsCompleted is not bool isCompleted)
        {
            return CreateIdValidationError("isCompleted", "IsCompleted is required.");
        }

        var (todoExists, updated) = await _subtaskService.UpdateCompletionAsync(
            userId,
            todoId,
            subtaskId,
            isCompleted,
            cancellationToken);

        if (!todoExists)
        {
            return CreateTodoNotFound(todoId);
        }

        if (updated is null)
        {
            return CreateSubtaskNotFound(todoId, subtaskId);
        }

        return Ok(updated);
    }

    [HttpDelete("{subtaskId:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiValidationErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(
        [FromRoute] int todoId,
        [FromRoute] int subtaskId,
        CancellationToken cancellationToken)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        if (todoId < TodoContractConstants.MinId)
        {
            return CreateIdValidationError("todoId", "TodoId must be a positive integer.");
        }

        if (subtaskId < TodoContractConstants.MinId)
        {
            return CreateIdValidationError("subtaskId", "SubtaskId must be a positive integer.");
        }

        var (todoExists, subtaskDeleted) = await _subtaskService.DeleteAsync(userId, todoId, subtaskId, cancellationToken);
        if (!todoExists)
        {
            return CreateTodoNotFound(todoId);
        }

        if (!subtaskDeleted)
        {
            return CreateSubtaskNotFound(todoId, subtaskId);
        }

        return NoContent();
    }

    private ActionResult CreateIdValidationError(string field, string message)
    {
        var error = ApiValidationErrorResponse.Create(
            new Dictionary<string, string[]> { [field] = new[] { message } },
            instance: HttpContext?.Request.Path.Value,
            traceId: Activity.Current?.Id ?? HttpContext?.TraceIdentifier);

        return new ObjectResult(error)
        {
            StatusCode = StatusCodes.Status400BadRequest,
            ContentTypes = { ProblemJsonMediaType }
        };
    }

    private ActionResult CreateInvalidRequest(string detail)
    {
        var error = ApiErrorResponse.InvalidRequest(
            detail,
            instance: HttpContext?.Request.Path.Value,
            traceId: Activity.Current?.Id ?? HttpContext?.TraceIdentifier);

        return new ObjectResult(error)
        {
            StatusCode = StatusCodes.Status400BadRequest,
            ContentTypes = { ProblemJsonMediaType }
        };
    }

    private ActionResult CreateTodoNotFound(int todoId)
    {
        var error = ApiErrorResponse.TodoNotFound(
            todoId,
            instance: HttpContext?.Request.Path.Value,
            traceId: Activity.Current?.Id ?? HttpContext?.TraceIdentifier);

        return new ObjectResult(error)
        {
            StatusCode = StatusCodes.Status404NotFound,
            ContentTypes = { ProblemJsonMediaType }
        };
    }

    private ActionResult CreateSubtaskNotFound(int todoId, int subtaskId)
    {
        var error = ApiErrorResponse.SubtaskNotFound(
            todoId,
            subtaskId,
            instance: HttpContext?.Request.Path.Value,
            traceId: Activity.Current?.Id ?? HttpContext?.TraceIdentifier);

        return new ObjectResult(error)
        {
            StatusCode = StatusCodes.Status404NotFound,
            ContentTypes = { ProblemJsonMediaType }
        };
    }
}
