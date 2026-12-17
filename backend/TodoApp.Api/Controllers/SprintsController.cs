using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TodoApp.Api.Configuration;
using TodoApp.Api.Contracts;
using TodoApp.Api.Services;

namespace TodoApp.Api.Controllers;

/// <summary>
/// Manages project-scoped backlog ordering, sprint planning, and sprint lifecycle operations.
/// </summary>
[ApiController]
[Authorize]
[Route("api/projects/{projectId:int}")]
public sealed class SprintsController : ControllerBase
{
    private readonly ISprintService _sprintService;

    public SprintsController(ISprintService sprintService)
    {
        _sprintService = sprintService;
    }

    [HttpGet("backlog")]
    [ProducesResponseType(typeof(BacklogResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BacklogResponseDto>> GetBacklog(
        int projectId,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _sprintService.GetBacklogAsync(projectId, userId, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : MapError(result);
    }

    [HttpPut("backlog/reorder")]
    [ProducesResponseType(typeof(IReadOnlyList<IssueDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<IssueDto>>> ReorderBacklog(
        int projectId,
        [FromBody] ReorderIssuesRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _sprintService.ReorderBacklogAsync(projectId, userId, request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : MapError(result);
    }

    [HttpPut("issues/{issueId:int}/sprint")]
    [ProducesResponseType(typeof(IssueDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<IssueDto>> MoveIssueToSprint(
        int projectId,
        int issueId,
        [FromBody] MoveIssueToSprintRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _sprintService.MoveIssueToSprintAsync(projectId, issueId, userId, request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : MapError(result);
    }

    [HttpGet("sprints")]
    [ProducesResponseType(typeof(IReadOnlyList<SprintDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<SprintDto>>> GetSprints(
        int projectId,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _sprintService.GetSprintsAsync(projectId, userId, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : MapError(result);
    }

    [HttpGet("sprints/{sprintId:int}")]
    [ProducesResponseType(typeof(SprintWithIssuesDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SprintWithIssuesDto>> GetSprint(
        int projectId,
        int sprintId,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _sprintService.GetSprintByIdAsync(projectId, sprintId, userId, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : MapError(result);
    }

    [HttpPost("sprints")]
    [ProducesResponseType(typeof(SprintDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SprintDto>> CreateSprint(
        int projectId,
        [FromBody] CreateSprintRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _sprintService.CreateSprintAsync(projectId, userId, request, cancellationToken);
        if (!result.IsSuccess)
        {
            return MapError(result);
        }

        return CreatedAtAction(
            nameof(GetSprint),
            new { projectId, sprintId = result.Value!.Id },
            result.Value);
    }

    [HttpPut("sprints/{sprintId:int}")]
    [ProducesResponseType(typeof(SprintDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SprintDto>> UpdateSprint(
        int projectId,
        int sprintId,
        [FromBody] UpdateSprintRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _sprintService.UpdateSprintAsync(projectId, sprintId, userId, request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : MapError(result);
    }

    [HttpPost("sprints/{sprintId:int}/start")]
    [ProducesResponseType(typeof(SprintDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SprintDto>> StartSprint(
        int projectId,
        int sprintId,
        [FromBody] StartSprintRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _sprintService.StartSprintAsync(
            projectId,
            sprintId,
            userId,
            request ?? new StartSprintRequest(),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : MapError(result);
    }

    [HttpPost("sprints/{sprintId:int}/complete")]
    [ProducesResponseType(typeof(SprintDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SprintDto>> CompleteSprint(
        int projectId,
        int sprintId,
        [FromBody] CompleteSprintRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _sprintService.CompleteSprintAsync(
            projectId,
            sprintId,
            userId,
            request ?? new CompleteSprintRequest(),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : MapError(result);
    }

    [HttpPut("sprints/{sprintId:int}/reorder")]
    [ProducesResponseType(typeof(IReadOnlyList<IssueDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<IReadOnlyList<IssueDto>>> ReorderSprintIssues(
        int projectId,
        int sprintId,
        [FromBody] ReorderIssuesRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _sprintService.ReorderSprintIssuesAsync(projectId, sprintId, userId, request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : MapError(result);
    }

    private ActionResult MapError<T>(ProjectOperationResult<T> result)
    {
        var traceId = Activity.Current?.Id ?? HttpContext?.TraceIdentifier;
        var instance = Request?.Path.Value;

        return result.Status switch
        {
            ProjectOperationStatus.NotFound => ProblemResult(new ApiErrorResponse
            {
                Type = ApiErrorTypes.NotFound,
                Title = "Not Found",
                Status = StatusCodes.Status404NotFound,
                Detail = result.ErrorMessage ?? "The requested resource was not found.",
                Instance = instance,
                ErrorCode = ApiErrorCodes.TodoNotFound,
                TraceId = traceId
            }),
            ProjectOperationStatus.Forbidden => ProblemResult(new ApiErrorResponse
            {
                Type = ApiErrorTypes.Forbidden,
                Title = "Forbidden",
                Status = StatusCodes.Status403Forbidden,
                Detail = result.ErrorMessage ?? "You do not have permission to perform this action.",
                Instance = instance,
                ErrorCode = ApiErrorCodes.Forbidden,
                TraceId = traceId
            }),
            ProjectOperationStatus.Conflict => ProblemResult(new ApiErrorResponse
            {
                Type = ApiErrorTypes.Conflict,
                Title = "Conflict",
                Status = StatusCodes.Status409Conflict,
                Detail = result.ErrorMessage ?? "The request conflicts with the current resource state.",
                Instance = instance,
                ErrorCode = ApiErrorCodes.Conflict,
                TraceId = traceId
            }),
            _ => ProblemResult(new ApiErrorResponse
            {
                Type = ApiErrorTypes.ValidationFailed,
                Title = "Validation failed",
                Status = StatusCodes.Status400BadRequest,
                Detail = result.ErrorMessage ?? "The request payload is invalid.",
                Instance = instance,
                ErrorCode = ApiErrorCodes.ValidationError,
                TraceId = traceId
            })
        };
    }

    private static ObjectResult ProblemResult(ApiErrorResponse error) =>
        new(error)
        {
            StatusCode = error.Status,
            ContentTypes = { "application/problem+json" }
        };
}
