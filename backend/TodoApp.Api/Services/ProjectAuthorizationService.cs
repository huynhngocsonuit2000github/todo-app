using Microsoft.EntityFrameworkCore;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;

namespace TodoApp.Api.Services;

/// <summary>
/// Resolves project-local membership from the database and enforces role-based access rules.
/// </summary>
public sealed class ProjectAuthorizationService : IProjectAuthorizationService
{
    private readonly TodoDbContext _dbContext;

    public ProjectAuthorizationService(TodoDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<ProjectAccessContext?> GetProjectAccessAsync(
        int projectId,
        string userId,
        CancellationToken cancellationToken = default)
    {
        if (projectId <= 0 || string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        return await _dbContext.ProjectMembers
            .AsNoTracking()
            .Where(member => member.ProjectId == projectId && member.UserId == userId)
            .Select(member => new ProjectAccessContext(
                member.ProjectId,
                member.Project.Status,
                member.Role))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public bool HasRoleAtLeast(ProjectRole actualRole, ProjectRole minimumRole)
    {
        // Enum values: Owner = 0, Admin = 1, Member = 2, Viewer = 3 (lower numeric value = higher privilege)
        return (int)actualRole <= (int)minimumRole;
    }

    public bool CanManageSettings(ProjectRole role) =>
        role is ProjectRole.Owner or ProjectRole.Admin;

    public bool CanManageMembers(ProjectRole role) =>
        role is ProjectRole.Owner or ProjectRole.Admin;

    public bool CanMutateMember(ProjectRole actorRole, ProjectRole targetCurrentRole, ProjectRole? targetNewRole = null)
    {
        if (!CanManageMembers(actorRole))
        {
            return false;
        }

        // Owner cannot be removed or demoted.
        if (targetCurrentRole == ProjectRole.Owner)
        {
            return false;
        }

        // Nobody can be added or promoted to Owner.
        if (targetNewRole == ProjectRole.Owner)
        {
            return false;
        }

        return true;
    }
}
