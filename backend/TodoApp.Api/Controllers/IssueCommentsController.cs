using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TodoApp.Api.Configuration;
using TodoApp.Api.Contracts;
using TodoApp.Api.Services;

namespace TodoApp.Api.Controllers;

/// <summary>
/// Manages project-scoped issue comments and member mentions.
/// </summary>
[ApiController]
[Authorize]
[Route("api/projects/{projectId:int}/issues/{issueId:int}/comments")]
public sealed class IssueCommentsController : ControllerBase
{
    private readonly IIssueCommentService _commentService;

    public IssueCommentsController(IIssueCommentService commentService)
    {
        _commentService = commentService;
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<IssueCommentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<IssueCommentDto>>> GetIssueComments(
        int projectId,
        int issueId,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _commentService.GetCommentsAsync(projectId, issueId, userId, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : MapError(result);
    }

    [HttpPost]
    [ProducesResponseType(typeof(IssueCommentDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<IssueCommentDto>> CreateIssueComment(
        int projectId,
        int issueId,
        [FromBody] CreateIssueCommentRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _commentService.CreateCommentAsync(projectId, issueId, userId, request, cancellationToken);
        if (!result.IsSuccess)
        {
            return MapError(result);
        }

        return CreatedAtAction(
            nameof(GetIssueComments),
            new { projectId, issueId },
            result.Value);
    }

    [HttpPut("{commentId:int}")]
    [ProducesResponseType(typeof(IssueCommentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<IssueCommentDto>> UpdateIssueComment(
        int projectId,
        int issueId,
        int commentId,
        [FromBody] UpdateIssueCommentRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _commentService.UpdateCommentAsync(projectId, issueId, commentId, userId, request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : MapError(result);
    }

    [HttpDelete("{commentId:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteIssueComment(
        int projectId,
        int issueId,
        int commentId,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _commentService.DeleteCommentAsync(projectId, issueId, commentId, userId, cancellationToken);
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
                Detail = result.ErrorMessage,
                TraceId = traceId
            }),
            ProjectOperationStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse
            {
                Type = ApiErrorTypes.Forbidden,
                Title = "Forbidden",
                Status = StatusCodes.Status403Forbidden,
                Detail = result.ErrorMessage,
                TraceId = traceId
            }),
            ProjectOperationStatus.Conflict => Conflict(new ApiErrorResponse
            {
                Type = ApiErrorTypes.Conflict,
                Title = "Conflict",
                Status = StatusCodes.Status409Conflict,
                Detail = result.ErrorMessage,
                TraceId = traceId
            }),
            _ => BadRequest(new ApiErrorResponse
            {
                Type = ApiErrorTypes.ValidationFailed,
                Title = "Validation Failed",
                Status = StatusCodes.Status400BadRequest,
                Detail = result.ErrorMessage,
                TraceId = traceId
            })
        };
    }
}
