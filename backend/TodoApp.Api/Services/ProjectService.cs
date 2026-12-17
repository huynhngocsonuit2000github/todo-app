using Microsoft.EntityFrameworkCore;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;

namespace TodoApp.Api.Services;

/// <summary>
/// Manages private project workspaces, lifecycle transitions, and project-local membership.
/// </summary>
public sealed class ProjectService : IProjectService
{
    private readonly TodoDbContext _dbContext;
    private readonly IProjectAuthorizationService _authorizationService;
    private readonly TimeProvider _timeProvider;

    public ProjectService(
        TodoDbContext dbContext,
        IProjectAuthorizationService authorizationService,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _authorizationService = authorizationService;
        _timeProvider = timeProvider;
    }

    public async Task<IReadOnlyList<ProjectDto>> GetProjectsAsync(
        string userId,
        bool includeArchived = false,
        CancellationToken cancellationToken = default)
    {
        var query = _dbContext.ProjectMembers
            .AsNoTracking()
            .Where(member => member.UserId == userId);

        if (!includeArchived)
        {
            query = query.Where(member => member.Project.Status == ProjectStatus.Active);
        }

        return await query
            .OrderBy(member => member.Project.Status)
            .ThenBy(member => member.Project.Name)
            .Select(member => new ProjectDto(
                member.Project.Id,
                member.Project.Name,
                member.Project.Key,
                member.Project.Description,
                member.Project.Status,
                member.Role,
                member.Project.Members.Count,
                member.Project.CreatedByUserId,
                member.Project.CreatedAtUtc,
                member.Project.UpdatedAtUtc,
                member.Project.ArchivedAtUtc))
            .ToListAsync(cancellationToken);
    }

    public async Task<ProjectDto?> GetProjectByIdAsync(
        int projectId,
        string userId,
        CancellationToken cancellationToken = default)
    {
        return await _dbContext.ProjectMembers
            .AsNoTracking()
            .Where(member => member.ProjectId == projectId && member.UserId == userId)
            .Select(member => new ProjectDto(
                member.Project.Id,
                member.Project.Name,
                member.Project.Key,
                member.Project.Description,
                member.Project.Status,
                member.Role,
                member.Project.Members.Count,
                member.Project.CreatedByUserId,
                member.Project.CreatedAtUtc,
                member.Project.UpdatedAtUtc,
                member.Project.ArchivedAtUtc))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<ProjectOperationResult<ProjectDto>> CreateProjectAsync(
        string userId,
        CreateProjectRequest request,
        CancellationToken cancellationToken = default)
    {
        var trimmedName = request.Name.Trim();
        if (string.IsNullOrWhiteSpace(trimmedName))
        {
            return ProjectOperationResult<ProjectDto>.ValidationError("Project name is required.");
        }

        var normalizedKey = request.Key.Trim().ToUpperInvariant();
        var keyExists = await _dbContext.Projects
            .AsNoTracking()
            .AnyAsync(project => project.NormalizedKey == normalizedKey, cancellationToken);

        if (keyExists)
        {
            return ProjectOperationResult<ProjectDto>.Conflict($"Project key '{normalizedKey}' is already in use.");
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var project = new Project
        {
            Name = trimmedName,
            Key = normalizedKey,
            NormalizedKey = normalizedKey,
            Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
            Status = ProjectStatus.Active,
            CreatedByUserId = userId,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        var ownerMember = new ProjectMember
        {
            Project = project,
            UserId = userId,
            Role = ProjectRole.Owner,
            JoinedAtUtc = now,
            UpdatedAtUtc = now
        };

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        _dbContext.Projects.Add(project);
        _dbContext.ProjectMembers.Add(ownerMember);

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return ProjectOperationResult<ProjectDto>.Conflict($"Project key '{normalizedKey}' is already in use.");
        }

        return ProjectOperationResult<ProjectDto>.Ok(new ProjectDto(
            project.Id,
            project.Name,
            project.Key,
            project.Description,
            project.Status,
            ProjectRole.Owner,
            1,
            project.CreatedByUserId,
            project.CreatedAtUtc,
            project.UpdatedAtUtc,
            project.ArchivedAtUtc));
    }

    public async Task<ProjectOperationResult<ProjectDto>> UpdateProjectAsync(
        int projectId,
        string userId,
        UpdateProjectRequest request,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<ProjectDto>.NotFound();
        }

        if (!_authorizationService.CanManageSettings(access.Role))
        {
            return ProjectOperationResult<ProjectDto>.Forbidden("Only project owners and admins can update project settings.");
        }

        if (access.Status == ProjectStatus.Archived)
        {
            return ProjectOperationResult<ProjectDto>.Conflict("Archived projects cannot be modified. Restore the project first.");
        }

        var trimmedName = request.Name.Trim();
        if (string.IsNullOrWhiteSpace(trimmedName))
        {
            return ProjectOperationResult<ProjectDto>.ValidationError("Project name is required.");
        }

        var project = await _dbContext.Projects
            .FirstOrDefaultAsync(p => p.Id == projectId, cancellationToken);
        if (project is null)
        {
            return ProjectOperationResult<ProjectDto>.NotFound();
        }

        project.Name = trimmedName;
        project.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        project.UpdatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;

        await _dbContext.SaveChangesAsync(cancellationToken);

        var dto = await GetProjectByIdAsync(projectId, userId, cancellationToken);
        return ProjectOperationResult<ProjectDto>.Ok(dto!);
    }

    public async Task<ProjectOperationResult<ProjectDto>> ArchiveProjectAsync(
        int projectId,
        string userId,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<ProjectDto>.NotFound();
        }

        if (!_authorizationService.CanManageSettings(access.Role))
        {
            return ProjectOperationResult<ProjectDto>.Forbidden("Only project owners and admins can archive a project.");
        }

        var project = await _dbContext.Projects
            .FirstOrDefaultAsync(p => p.Id == projectId, cancellationToken);
        if (project is null)
        {
            return ProjectOperationResult<ProjectDto>.NotFound();
        }

        if (project.Status != ProjectStatus.Archived)
        {
            var now = _timeProvider.GetUtcNow().UtcDateTime;
            project.Status = ProjectStatus.Archived;
            project.ArchivedAtUtc = now;
            project.UpdatedAtUtc = now;
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var dto = await GetProjectByIdAsync(projectId, userId, cancellationToken);
        return ProjectOperationResult<ProjectDto>.Ok(dto!);
    }

    public async Task<ProjectOperationResult<ProjectDto>> RestoreProjectAsync(
        int projectId,
        string userId,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<ProjectDto>.NotFound();
        }

        if (!_authorizationService.CanManageSettings(access.Role))
        {
            return ProjectOperationResult<ProjectDto>.Forbidden("Only project owners and admins can restore a project.");
        }

        var project = await _dbContext.Projects
            .FirstOrDefaultAsync(p => p.Id == projectId, cancellationToken);
        if (project is null)
        {
            return ProjectOperationResult<ProjectDto>.NotFound();
        }

        if (project.Status != ProjectStatus.Active)
        {
            project.Status = ProjectStatus.Active;
            project.ArchivedAtUtc = null;
            project.UpdatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var dto = await GetProjectByIdAsync(projectId, userId, cancellationToken);
        return ProjectOperationResult<ProjectDto>.Ok(dto!);
    }

    public async Task<ProjectOperationResult<IReadOnlyList<ProjectMemberDto>>> GetMembersAsync(
        int projectId,
        string userId,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<IReadOnlyList<ProjectMemberDto>>.NotFound();
        }

        var members = await _dbContext.ProjectMembers
            .AsNoTracking()
            .Where(member => member.ProjectId == projectId)
            .OrderBy(member => member.Role)
            .ThenBy(member => member.User.DisplayName)
            .ThenBy(member => member.User.Email)
            .Select(member => new ProjectMemberDto(
                member.Id,
                member.ProjectId,
                member.UserId,
                member.User.Email ?? string.Empty,
                member.User.DisplayName,
                member.Role,
                member.JoinedAtUtc,
                member.UpdatedAtUtc))
            .ToListAsync(cancellationToken);

        return ProjectOperationResult<IReadOnlyList<ProjectMemberDto>>.Ok(members);
    }

    public async Task<ProjectOperationResult<ProjectMemberDto>> AddMemberAsync(
        int projectId,
        string userId,
        AddProjectMemberRequest request,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<ProjectMemberDto>.NotFound();
        }

        if (!_authorizationService.CanManageMembers(access.Role))
        {
            return ProjectOperationResult<ProjectMemberDto>.Forbidden("Only project owners and admins can add members.");
        }

        if (access.Status == ProjectStatus.Archived)
        {
            return ProjectOperationResult<ProjectMemberDto>.Conflict("Archived projects cannot be modified. Restore the project first.");
        }

        if (request.Role == ProjectRole.Owner)
        {
            return ProjectOperationResult<ProjectMemberDto>.Forbidden("Cannot assign Owner role when adding a member.");
        }

        var normalizedEmail = request.Email.Trim().ToUpperInvariant();
        var targetUser = await _dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail, cancellationToken);

        if (targetUser is null)
        {
            return ProjectOperationResult<ProjectMemberDto>.NotFound("No existing account matches that email address.");
        }

        var alreadyMember = await _dbContext.ProjectMembers
            .AsNoTracking()
            .AnyAsync(m => m.ProjectId == projectId && m.UserId == targetUser.Id, cancellationToken);

        if (alreadyMember)
        {
            return ProjectOperationResult<ProjectMemberDto>.Conflict("User is already a member of this project.");
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var member = new ProjectMember
        {
            ProjectId = projectId,
            UserId = targetUser.Id,
            Role = request.Role,
            JoinedAtUtc = now,
            UpdatedAtUtc = now
        };

        _dbContext.ProjectMembers.Add(member);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return ProjectOperationResult<ProjectMemberDto>.Ok(new ProjectMemberDto(
            member.Id,
            member.ProjectId,
            member.UserId,
            targetUser.Email ?? string.Empty,
            targetUser.DisplayName,
            member.Role,
            member.JoinedAtUtc,
            member.UpdatedAtUtc));
    }

    public async Task<ProjectOperationResult<ProjectMemberDto>> UpdateMemberRoleAsync(
        int projectId,
        int memberId,
        string userId,
        UpdateProjectMemberRoleRequest request,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<ProjectMemberDto>.NotFound();
        }

        if (!_authorizationService.CanManageMembers(access.Role))
        {
            return ProjectOperationResult<ProjectMemberDto>.Forbidden("Only project owners and admins can update member roles.");
        }

        if (access.Status == ProjectStatus.Archived)
        {
            return ProjectOperationResult<ProjectMemberDto>.Conflict("Archived projects cannot be modified. Restore the project first.");
        }

        var member = await _dbContext.ProjectMembers
            .Include(m => m.User)
            .FirstOrDefaultAsync(m => m.Id == memberId && m.ProjectId == projectId, cancellationToken);

        if (member is null)
        {
            return ProjectOperationResult<ProjectMemberDto>.NotFound("Project member was not found.");
        }

        if (!_authorizationService.CanMutateMember(access.Role, member.Role, request.Role))
        {
            return ProjectOperationResult<ProjectMemberDto>.Forbidden("Cannot demote the project owner or promote a member to owner.");
        }

        member.Role = request.Role;
        member.UpdatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
        await _dbContext.SaveChangesAsync(cancellationToken);

        return ProjectOperationResult<ProjectMemberDto>.Ok(new ProjectMemberDto(
            member.Id,
            member.ProjectId,
            member.UserId,
            member.User.Email ?? string.Empty,
            member.User.DisplayName,
            member.Role,
            member.JoinedAtUtc,
            member.UpdatedAtUtc));
    }

    public async Task<ProjectOperationResult<bool>> RemoveMemberAsync(
        int projectId,
        int memberId,
        string userId,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<bool>.NotFound();
        }

        if (!_authorizationService.CanManageMembers(access.Role))
        {
            return ProjectOperationResult<bool>.Forbidden("Only project owners and admins can remove members.");
        }

        if (access.Status == ProjectStatus.Archived)
        {
            return ProjectOperationResult<bool>.Conflict("Archived projects cannot be modified. Restore the project first.");
        }

        var member = await _dbContext.ProjectMembers
            .FirstOrDefaultAsync(m => m.Id == memberId && m.ProjectId == projectId, cancellationToken);

        if (member is null)
        {
            return ProjectOperationResult<bool>.NotFound("Project member was not found.");
        }

        if (!_authorizationService.CanMutateMember(access.Role, member.Role))
        {
            return ProjectOperationResult<bool>.Forbidden("The project owner cannot be removed.");
        }

        _dbContext.ProjectMembers.Remove(member);

        // Policy: unassign affected open issues when a member is removed from the project.
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var openAssignedIssues = await _dbContext.Issues
            .Where(i =>
                i.ProjectId == projectId &&
                i.AssigneeUserId == member.UserId &&
                !i.IsArchived &&
                i.Status != IssueStatus.Done)
            .ToListAsync(cancellationToken);

        foreach (var issue in openAssignedIssues)
        {
            var previousAssignee = issue.AssigneeUserId;
            issue.AssigneeUserId = null;
            issue.Version += 1;
            issue.UpdatedAtUtc = now;

            _dbContext.IssueHistory.Add(new IssueHistory
            {
                IssueId = issue.Id,
                ProjectId = projectId,
                ActorUserId = userId,
                Action = "Unassigned",
                FieldName = nameof(Issue.AssigneeUserId),
                OldValue = previousAssignee,
                NewValue = null,
                OccurredAtUtc = now
            });
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        return ProjectOperationResult<bool>.Ok(true);
    }
}
