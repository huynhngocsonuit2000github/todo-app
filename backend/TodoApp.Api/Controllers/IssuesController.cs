using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TodoApp.Api.Configuration;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;
using TodoApp.Api.Services;

namespace TodoApp.Api.Controllers;

/// <summary>
/// Manages project-scoped issues, hierarchy, assignment, and audit history.
/// </summary>
[ApiController]
[Authorize]
[Route("api/projects/{projectId:int}/issues")]
public sealed class IssuesController : ControllerBase
{
    private readonly IIssueService _issueService;

    public IssuesController(IIssueService issueService)
    {
        _issueService = issueService;
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<IssueDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<IssueDto>>> GetIssues(
        int projectId,
        [FromQuery] string? search = null,
        [FromQuery] IssueType? type = null,
        [FromQuery] IssueStatus? status = null,
        [FromQuery] IssuePriority? priority = null,
        [FromQuery] string? assigneeUserId = null,
        [FromQuery] int? parentIssueId = null,
        [FromQuery] bool includeArchived = false,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var filter = new IssueListFilter(search, type, status, priority, assigneeUserId, parentIssueId, includeArchived);
        var result = await _issueService.GetIssuesAsync(projectId, userId, filter, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : MapError(result);
    }

    [HttpGet("{issueId:int}")]
    [ProducesResponseType(typeof(IssueDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IssueDto>> GetIssue(
        int projectId,
        int issueId,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _issueService.GetIssueByIdAsync(projectId, issueId, userId, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : MapError(result);
    }

    [HttpGet("{issueId:int}/history")]
    [ProducesResponseType(typeof(IReadOnlyList<IssueHistoryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<IssueHistoryDto>>> GetIssueHistory(
        int projectId,
        int issueId,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _issueService.GetIssueHistoryAsync(projectId, issueId, userId, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : MapError(result);
    }

    [HttpPost]
    [ProducesResponseType(typeof(IssueDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<IssueDto>> CreateIssue(
        int projectId,
        [FromBody] CreateIssueRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _issueService.CreateIssueAsync(projectId, userId, request, cancellationToken);
        if (!result.IsSuccess)
        {
            return MapError(result);
        }

        return CreatedAtAction(
            nameof(GetIssue),
            new { projectId, issueId = result.Value!.Id },
            result.Value);
    }

    [HttpPut("{issueId:int}")]
    [ProducesResponseType(typeof(IssueDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<IssueDto>> UpdateIssue(
        int projectId,
        int issueId,
        [FromBody] UpdateIssueRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _issueService.UpdateIssueAsync(projectId, issueId, userId, request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : MapError(result);
    }

    [HttpPost("{issueId:int}/archive")]
    [ProducesResponseType(typeof(IssueDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<IssueDto>> ArchiveIssue(
        int projectId,
        int issueId,
        [FromQuery] int? version = null,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _issueService.ArchiveIssueAsync(projectId, issueId, userId, version, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : MapError(result);
    }

    [HttpGet("~/api/projects/{projectId:int}/board")]
    [ProducesResponseType(typeof(ProjectBoardDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProjectBoardDto>> GetBoard(
        int projectId,
        [FromQuery] int? sprintId = null,
        [FromQuery] string? search = null,
        [FromQuery] IssueType? type = null,
        [FromQuery] IssuePriority? priority = null,
        [FromQuery] string? assigneeUserId = null,
        [FromQuery] bool includeArchived = false,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var filter = new IssueListFilter(search, type, null, priority, assigneeUserId, null, includeArchived);
        var result = await _issueService.GetBoardAsync(projectId, userId, sprintId, filter, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : MapError(result);
    }

    [HttpPatch("{issueId:int}/status")]
    [ProducesResponseType(typeof(IssueDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<IssueDto>> UpdateIssueStatus(
        int projectId,
        int issueId,
        [FromBody] UpdateIssueStatusRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _issueService.UpdateIssueStatusAsync(projectId, issueId, userId, request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : MapError(result);
    }

    private ActionResult MapError<T>(ProjectOperationResult<T> result)
    {
        var traceId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;

        return result.Status switch
        {
            ProjectOperationStatus.NotFound => NotFound(new ApiErrorResponse
            {
                Type = ApiErrorTypes.NotFound,
                Title = "Not Found",
                Status = StatusCodes.Status404NotFound,
                Detail = result.ErrorMessage ?? "The requested resource was not found.",
                ErrorCode = "NOT_FOUND",
                TraceId = traceId
            }),
            ProjectOperationStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse
            {
                Type = ApiErrorTypes.Forbidden,
                Title = "Forbidden",
                Status = StatusCodes.Status403Forbidden,
                Detail = result.ErrorMessage ?? "You do not have permission to perform this action.",
                ErrorCode = ApiErrorCodes.Forbidden,
                TraceId = traceId
            }),
            ProjectOperationStatus.Conflict => Conflict(new ApiErrorResponse
            {
                Type = ApiErrorTypes.Conflict,
                Title = "Conflict",
                Status = StatusCodes.Status409Conflict,
                Detail = result.ErrorMessage ?? "The request conflicts with the current state of the resource.",
                ErrorCode = ApiErrorCodes.Conflict,
                TraceId = traceId
            }),
            _ => BadRequest(new ApiErrorResponse
            {
                Type = ApiErrorTypes.ValidationFailed,
                Title = "Bad Request",
                Status = StatusCodes.Status400BadRequest,
                Detail = result.ErrorMessage ?? "The request is invalid.",
                ErrorCode = ApiErrorCodes.ValidationError,
                TraceId = traceId
            })
        };
    }
}
