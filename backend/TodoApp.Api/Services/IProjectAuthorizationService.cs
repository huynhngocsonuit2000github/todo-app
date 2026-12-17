using TodoApp.Api.Entities;

namespace TodoApp.Api.Services;

/// <summary>
/// Resolved project membership and status context for an authenticated user.
/// </summary>
public sealed record ProjectAccessContext(
    int ProjectId,
    ProjectStatus Status,
    ProjectRole Role);

/// <summary>
/// Reusable server-side authorization service for project-scoped resources.
/// </summary>
public interface IProjectAuthorizationService
{
    Task<ProjectAccessContext?> GetProjectAccessAsync(
        int projectId,
        string userId,
        CancellationToken cancellationToken = default);

    bool HasRoleAtLeast(ProjectRole actualRole, ProjectRole minimumRole);

    bool CanManageSettings(ProjectRole role);

    bool CanManageMembers(ProjectRole role);

    bool CanMutateMember(ProjectRole actorRole, ProjectRole targetCurrentRole, ProjectRole? targetNewRole = null);
}
