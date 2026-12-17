using TodoApp.Api.Contracts;

namespace TodoApp.Api.Services;

public enum ProjectOperationStatus
{
    Success = 0,
    NotFound = 1,
    Forbidden = 2,
    Conflict = 3,
    ValidationError = 4
}

public sealed record ProjectOperationResult<T>(
    ProjectOperationStatus Status,
    T? Value = default,
    string? ErrorMessage = null)
{
    public bool IsSuccess => Status == ProjectOperationStatus.Success;

    public static ProjectOperationResult<T> Ok(T value) =>
        new(ProjectOperationStatus.Success, value);

    public static ProjectOperationResult<T> NotFound(string? message = null) =>
        new(ProjectOperationStatus.NotFound, default, message);

    public static ProjectOperationResult<T> Forbidden(string? message = null) =>
        new(ProjectOperationStatus.Forbidden, default, message);

    public static ProjectOperationResult<T> Conflict(string message) =>
        new(ProjectOperationStatus.Conflict, default, message);

    public static ProjectOperationResult<T> ValidationError(string message) =>
        new(ProjectOperationStatus.ValidationError, default, message);
}

public interface IProjectService
{
    Task<IReadOnlyList<ProjectDto>> GetProjectsAsync(
        string userId,
        bool includeArchived = false,
        CancellationToken cancellationToken = default);

    Task<ProjectDto?> GetProjectByIdAsync(
        int projectId,
        string userId,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<ProjectDto>> CreateProjectAsync(
        string userId,
        CreateProjectRequest request,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<ProjectDto>> UpdateProjectAsync(
        int projectId,
        string userId,
        UpdateProjectRequest request,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<ProjectDto>> ArchiveProjectAsync(
        int projectId,
        string userId,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<ProjectDto>> RestoreProjectAsync(
        int projectId,
        string userId,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<IReadOnlyList<ProjectMemberDto>>> GetMembersAsync(
        int projectId,
        string userId,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<ProjectMemberDto>> AddMemberAsync(
        int projectId,
        string userId,
        AddProjectMemberRequest request,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<ProjectMemberDto>> UpdateMemberRoleAsync(
        int projectId,
        int memberId,
        string userId,
        UpdateProjectMemberRoleRequest request,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<bool>> RemoveMemberAsync(
        int projectId,
        int memberId,
        string userId,
        CancellationToken cancellationToken = default);
}
