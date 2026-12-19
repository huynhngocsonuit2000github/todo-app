using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TodoApp.Api.Configuration;
using TodoApp.Api.Contracts;
using TodoApp.Api.Services;

namespace TodoApp.Api.Controllers;

/// <summary>
/// Exposes project-scoped dashboard overview, sprint progress, and member workload aggregation endpoints.
/// </summary>
[ApiController]
[Authorize]
[Route("api/projects/{projectId:int}/reports")]
public sealed class ProjectReportsController : ControllerBase
{
    private readonly IProjectReportService _projectReportService;

    public ProjectReportsController(IProjectReportService projectReportService)
    {
        _projectReportService = projectReportService ?? throw new ArgumentNullException(nameof(projectReportService));
    }

    /// <summary>
    /// Returns the complete project dashboard report: project progress, all sprint progress summaries,
    /// optional selected sprint details, and scoped member workload.
    /// </summary>
    [HttpGet("dashboard")]
    [ProducesResponseType(typeof(ProjectDashboardReportDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProjectDashboardReportDto>> GetDashboard(
        int projectId,
        [FromQuery] int? sprintId = null,
        [FromQuery] string? assigneeUserId = null,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _projectReportService.GetDashboardAsync(
            projectId,
            userId,
            sprintId,
            assigneeUserId,
            cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : MapError(result);
    }

    /// <summary>
    /// Returns progress metrics by status and story points for a single sprint in the project,
    /// preserving historical sprint scope for completed sprints.
    /// </summary>
    [HttpGet("sprints/{sprintId:int}")]
    [ProducesResponseType(typeof(SprintProgressReportDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SprintProgressReportDto>> GetSprintReport(
        int projectId,
        int sprintId,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _projectReportService.GetSprintReportAsync(
            projectId,
            sprintId,
            userId,
            cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : MapError(result);
    }

    /// <summary>
    /// Returns active open issue and story-point workload per project member plus explicit unassigned totals.
    /// </summary>
    [HttpGet("workload")]
    [ProducesResponseType(typeof(ProjectWorkloadSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProjectWorkloadSummaryDto>> GetWorkload(
        int projectId,
        [FromQuery] int? sprintId = null,
        [FromQuery] string? assigneeUserId = null,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _projectReportService.GetWorkloadAsync(
            projectId,
            userId,
            sprintId,
            assigneeUserId,
            cancellationToken);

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
                Detail = result.ErrorMessage ?? "You do not have permission to view this report.",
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
                Detail = result.ErrorMessage ?? "The request parameters are invalid.",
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
