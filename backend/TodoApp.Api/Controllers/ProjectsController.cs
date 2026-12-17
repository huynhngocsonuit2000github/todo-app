using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TodoApp.Api.Configuration;
using TodoApp.Api.Contracts;
using TodoApp.Api.Services;

namespace TodoApp.Api.Controllers;

/// <summary>
/// Manages private project workspaces and project-local membership.
/// </summary>
[ApiController]
[Authorize]
[Route("api/projects")]
public sealed class ProjectsController : ControllerBase
{
    private readonly IProjectService _projectService;

    public ProjectsController(IProjectService projectService)
    {
        _projectService = projectService;
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ProjectDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ProjectDto>>> GetProjects(
        [FromQuery] bool includeArchived = false,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var projects = await _projectService.GetProjectsAsync(userId, includeArchived, cancellationToken);
        return Ok(projects);
    }

    [HttpGet("{projectId:int}")]
    [ProducesResponseType(typeof(ProjectDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProjectDto>> GetProject(
        int projectId,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var project = await _projectService.GetProjectByIdAsync(projectId, userId, cancellationToken);
        if (project is null)
        {
            return NotFoundProblem("Project was not found.");
        }

        return Ok(project);
    }

    [HttpPost]
    [ProducesResponseType(typeof(ProjectDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProjectDto>> CreateProject(
        [FromBody] CreateProjectRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _projectService.CreateProjectAsync(userId, request, cancellationToken);
        if (!result.IsSuccess)
        {
            return MapError(result);
        }

        return CreatedAtAction(
            nameof(GetProject),
            new { projectId = result.Value!.Id },
            result.Value);
    }

    [HttpPut("{projectId:int}")]
    [ProducesResponseType(typeof(ProjectDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProjectDto>> UpdateProject(
        int projectId,
        [FromBody] UpdateProjectRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _projectService.UpdateProjectAsync(projectId, userId, request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : MapError(result);
    }

    [HttpPost("{projectId:int}/archive")]
    [ProducesResponseType(typeof(ProjectDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProjectDto>> ArchiveProject(
        int projectId,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _projectService.ArchiveProjectAsync(projectId, userId, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : MapError(result);
    }

    [HttpPost("{projectId:int}/restore")]
    [ProducesResponseType(typeof(ProjectDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProjectDto>> RestoreProject(
        int projectId,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _projectService.RestoreProjectAsync(projectId, userId, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : MapError(result);
    }

    [HttpGet("{projectId:int}/members")]
    [ProducesResponseType(typeof(IReadOnlyList<ProjectMemberDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<ProjectMemberDto>>> GetMembers(
        int projectId,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _projectService.GetMembersAsync(projectId, userId, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : MapError(result);
    }

    [HttpPost("{projectId:int}/members")]
    [ProducesResponseType(typeof(ProjectMemberDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProjectMemberDto>> AddMember(
        int projectId,
        [FromBody] AddProjectMemberRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _projectService.AddMemberAsync(projectId, userId, request, cancellationToken);
        if (!result.IsSuccess)
        {
            return MapError(result);
        }

        return Created($"/api/projects/{projectId}/members/{result.Value!.Id}", result.Value);
    }

    [HttpPatch("{projectId:int}/members/{memberId:int}")]
    [ProducesResponseType(typeof(ProjectMemberDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProjectMemberDto>> UpdateMemberRole(
        int projectId,
        int memberId,
        [FromBody] UpdateProjectMemberRoleRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _projectService.UpdateMemberRoleAsync(projectId, memberId, userId, request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : MapError(result);
    }

    [HttpDelete("{projectId:int}/members/{memberId:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RemoveMember(
        int projectId,
        int memberId,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _projectService.RemoveMemberAsync(projectId, memberId, userId, cancellationToken);
        return result.IsSuccess ? NoContent() : MapError(result);
    }

    private ActionResult MapError<T>(ProjectOperationResult<T> result)
    {
        var instance = Request?.Path.Value;
        var traceId = Activity.Current?.Id ?? HttpContext?.TraceIdentifier;

        return result.Status switch
        {
            ProjectOperationStatus.NotFound => NotFoundProblem(result.ErrorMessage ?? "Project was not found."),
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

    private ObjectResult NotFoundProblem(string detail) =>
        ProblemResult(new ApiErrorResponse
        {
            Type = ApiErrorTypes.NotFound,
            Title = "Not Found",
            Status = StatusCodes.Status404NotFound,
            Detail = detail,
            Instance = Request?.Path.Value,
            ErrorCode = ApiErrorCodes.TodoNotFound,
            TraceId = Activity.Current?.Id ?? HttpContext?.TraceIdentifier
        });

    private static ObjectResult ProblemResult(ApiErrorResponse error) =>
        new(error)
        {
            StatusCode = error.Status,
            ContentTypes = { "application/problem+json" }
        };
}
