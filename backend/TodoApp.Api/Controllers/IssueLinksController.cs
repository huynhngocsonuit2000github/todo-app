using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TodoApp.Api.Configuration;
using TodoApp.Api.Contracts;
using TodoApp.Api.Services;

namespace TodoApp.Api.Controllers;

/// <summary>
/// Manages directional blocking links and symmetric related links between issues in a project.
/// </summary>
[ApiController]
[Authorize]
[Route("api/projects/{projectId:int}/issues/{issueId:int}/links")]
public sealed class IssueLinksController : ControllerBase
{
    private readonly IIssueLinkService _issueLinkService;

    public IssueLinksController(IIssueLinkService issueLinkService)
    {
        _issueLinkService = issueLinkService;
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<IssueLinkDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<IssueLinkDto>>> GetIssueLinks(
        int projectId,
        int issueId,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _issueLinkService.GetIssueLinksAsync(projectId, issueId, userId, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : MapError(result);
    }

    [HttpPost]
    [ProducesResponseType(typeof(IssueLinkDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<IssueLinkDto>> CreateIssueLink(
        int projectId,
        int issueId,
        [FromBody] CreateIssueLinkRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _issueLinkService.CreateIssueLinkAsync(projectId, issueId, userId, request, cancellationToken);
        if (!result.IsSuccess)
        {
            return MapError(result);
        }

        return CreatedAtAction(
            nameof(GetIssueLinks),
            new { projectId, issueId },
            result.Value);
    }

    [HttpDelete("{linkId:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteIssueLink(
        int projectId,
        int issueId,
        int linkId,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _issueLinkService.DeleteIssueLinkAsync(projectId, issueId, linkId, userId, cancellationToken);
        return result.IsSuccess ? NoContent() : MapError(result);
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
                Detail = result.ErrorMessage ?? "The requested issue or link was not found.",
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
                Detail = result.ErrorMessage ?? "The request conflicts with the current issue link state.",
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
