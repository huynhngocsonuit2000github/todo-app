using Microsoft.EntityFrameworkCore;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;

namespace TodoApp.Api.Services;

/// <summary>
/// Default implementation of <see cref="IIssueService"/> enforcing project membership,
/// hierarchy rules, atomic per-project key allocation, optimistic concurrency, and audit history.
/// </summary>
public sealed class IssueService : IIssueService
{
    private readonly TodoDbContext _dbContext;
    private readonly IProjectAuthorizationService _authorizationService;
    private readonly IIssueHistoryWriter _historyWriter;
    private readonly TimeProvider _timeProvider;

    public IssueService(
        TodoDbContext dbContext,
        IProjectAuthorizationService authorizationService,
        IIssueHistoryWriter historyWriter,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _authorizationService = authorizationService;
        _historyWriter = historyWriter;
        _timeProvider = timeProvider;
    }

    public async Task<ProjectOperationResult<IReadOnlyList<IssueDto>>> GetIssuesAsync(
        int projectId,
        string userId,
        IssueListFilter? filter = null,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<IReadOnlyList<IssueDto>>.NotFound();
        }

        var query = _dbContext.Issues
            .AsNoTracking()
            .Where(issue => issue.ProjectId == projectId);

        if (filter is null || !filter.IncludeArchived)
        {
            query = query.Where(issue => !issue.IsArchived);
        }

        if (filter is not null)
        {
            if (filter.Type.HasValue)
            {
                query = query.Where(issue => issue.Type == filter.Type.Value);
            }

            if (filter.Status.HasValue)
            {
                query = query.Where(issue => issue.Status == filter.Status.Value);
            }

            if (filter.Priority.HasValue)
            {
                query = query.Where(issue => issue.Priority == filter.Priority.Value);
            }

            if (!string.IsNullOrWhiteSpace(filter.AssigneeUserId))
            {
                var assigneeId = filter.AssigneeUserId.Trim();
                if (string.Equals(assigneeId, "unassigned", StringComparison.OrdinalIgnoreCase))
                {
                    query = query.Where(issue => issue.AssigneeUserId == null);
                }
                else
                {
                    query = query.Where(issue => issue.AssigneeUserId == assigneeId);
                }
            }

            if (filter.ParentIssueId.HasValue)
            {
                query = query.Where(issue => issue.ParentIssueId == filter.ParentIssueId.Value);
            }

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var term = filter.Search.Trim().ToLowerInvariant();
                query = query.Where(issue =>
                    issue.Title.ToLower().Contains(term) ||
                    issue.Key.ToLower().Contains(term) ||
                    (issue.Description != null && issue.Description.ToLower().Contains(term)));
            }
        }

        var issues = await ProjectIssueQuery(query)
            .OrderByDescending(issue => issue.IssueNumber)
            .ToListAsync(cancellationToken);

        return ProjectOperationResult<IReadOnlyList<IssueDto>>.Ok(issues);
    }

    public async Task<ProjectOperationResult<IssueDto>> GetIssueByIdAsync(
        int projectId,
        int issueId,
        string userId,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<IssueDto>.NotFound();
        }

        var issue = await ProjectIssueQuery(
                _dbContext.Issues
                    .AsNoTracking()
                    .Where(i => i.ProjectId == projectId && i.Id == issueId))
            .FirstOrDefaultAsync(cancellationToken);

        if (issue is null)
        {
            return ProjectOperationResult<IssueDto>.NotFound("Issue was not found.");
        }

        return ProjectOperationResult<IssueDto>.Ok(issue);
    }

    public async Task<ProjectOperationResult<IReadOnlyList<IssueHistoryDto>>> GetIssueHistoryAsync(
        int projectId,
        int issueId,
        string userId,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<IReadOnlyList<IssueHistoryDto>>.NotFound();
        }

        var issueExists = await _dbContext.Issues
            .AsNoTracking()
            .AnyAsync(i => i.ProjectId == projectId && i.Id == issueId, cancellationToken);

        if (!issueExists)
        {
            return ProjectOperationResult<IReadOnlyList<IssueHistoryDto>>.NotFound("Issue was not found.");
        }

        var history = await _dbContext.IssueHistory
            .AsNoTracking()
            .Where(h => h.ProjectId == projectId && h.IssueId == issueId)
            .OrderByDescending(h => h.OccurredAtUtc)
            .ThenByDescending(h => h.Id)
            .Select(h => new IssueHistoryDto(
                h.Id,
                h.IssueId,
                h.ActorUserId,
                h.ActorUser.DisplayName,
                h.Action,
                h.FieldName,
                h.OldValue,
                h.NewValue,
                h.OccurredAtUtc))
            .ToListAsync(cancellationToken);

        return ProjectOperationResult<IReadOnlyList<IssueHistoryDto>>.Ok(history);
    }

    public async Task<ProjectOperationResult<IssueDto>> CreateIssueAsync(
        int projectId,
        string userId,
        CreateIssueRequest request,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<IssueDto>.NotFound();
        }

        if (!_authorizationService.HasRoleAtLeast(access.Role, ProjectRole.Member))
        {
            return ProjectOperationResult<IssueDto>.Forbidden("Viewers cannot create issues.");
        }

        if (access.Status == ProjectStatus.Archived)
        {
            return ProjectOperationResult<IssueDto>.Conflict("Archived projects cannot be modified.");
        }

        var normalizedTitle = request.Title.Trim();
        if (string.IsNullOrEmpty(normalizedTitle))
        {
            return ProjectOperationResult<IssueDto>.ValidationError("Issue title is required.");
        }

        var assigneeId = NormalizeOptionalId(request.AssigneeUserId);
        if (assigneeId is not null)
        {
            var isEligibleAssignee = await _dbContext.ProjectMembers
                .AsNoTracking()
                .AnyAsync(m => m.ProjectId == projectId && m.UserId == assigneeId, cancellationToken);

            if (!isEligibleAssignee)
            {
                return ProjectOperationResult<IssueDto>.ValidationError("Assignee must be an active member of this project.");
            }
        }

        var parentError = await ValidateParentHierarchyAsync(
            projectId,
            issueId: null,
            request.Type,
            request.ParentIssueId,
            cancellationToken);

        if (parentError is not null)
        {
            return ProjectOperationResult<IssueDto>.ValidationError(parentError);
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        var project = await _dbContext.Projects
            .FirstOrDefaultAsync(p => p.Id == projectId, cancellationToken);

        if (project is null)
        {
            return ProjectOperationResult<IssueDto>.NotFound();
        }

        var issueNumber = project.NextIssueNumber;
        project.NextIssueNumber = issueNumber + 1;

        var key = $"{project.Key}-{issueNumber}";
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        var issue = new Issue
        {
            ProjectId = projectId,
            IssueNumber = issueNumber,
            Key = key,
            NormalizedKey = key.ToUpperInvariant(),
            Type = request.Type,
            Title = normalizedTitle,
            Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
            Status = request.Status,
            Priority = request.Priority,
            ReporterUserId = userId,
            AssigneeUserId = assigneeId,
            ParentIssueId = request.ParentIssueId,
            DeadlineUtc = request.DeadlineUtc?.ToUniversalTime(),
            StoryPoints = request.StoryPoints,
            IsArchived = false,
            Version = 1,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        _dbContext.Issues.Add(issue);
        _historyWriter.RecordCreated(issue, userId, now);

        await _dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await GetIssueByIdAsync(projectId, issue.Id, userId, cancellationToken);
    }

    public async Task<ProjectOperationResult<IssueDto>> UpdateIssueAsync(
        int projectId,
        int issueId,
        string userId,
        UpdateIssueRequest request,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<IssueDto>.NotFound();
        }

        if (!_authorizationService.HasRoleAtLeast(access.Role, ProjectRole.Member))
        {
            return ProjectOperationResult<IssueDto>.Forbidden("Viewers cannot update issues.");
        }

        if (access.Status == ProjectStatus.Archived)
        {
            return ProjectOperationResult<IssueDto>.Conflict("Archived projects cannot be modified.");
        }

        var issue = await _dbContext.Issues
            .FirstOrDefaultAsync(i => i.ProjectId == projectId && i.Id == issueId, cancellationToken);

        if (issue is null)
        {
            return ProjectOperationResult<IssueDto>.NotFound("Issue was not found.");
        }

        if (issue.IsArchived)
        {
            return ProjectOperationResult<IssueDto>.Conflict("Archived issues cannot be modified.");
        }

        if (request.Version.HasValue && request.Version.Value != issue.Version)
        {
            return ProjectOperationResult<IssueDto>.Conflict("The issue was modified by another user. Refresh and try again.");
        }

        var normalizedTitle = request.Title.Trim();
        if (string.IsNullOrEmpty(normalizedTitle))
        {
            return ProjectOperationResult<IssueDto>.ValidationError("Issue title is required.");
        }

        var assigneeId = NormalizeOptionalId(request.AssigneeUserId);
        if (assigneeId is not null)
        {
            var isEligibleAssignee = await _dbContext.ProjectMembers
                .AsNoTracking()
                .AnyAsync(m => m.ProjectId == projectId && m.UserId == assigneeId, cancellationToken);

            if (!isEligibleAssignee)
            {
                return ProjectOperationResult<IssueDto>.ValidationError("Assignee must be an active member of this project.");
            }
        }

        var parentError = await ValidateParentHierarchyAsync(
            projectId,
            issue.Id,
            request.Type,
            request.ParentIssueId,
            cancellationToken);

        if (parentError is not null)
        {
            return ProjectOperationResult<IssueDto>.ValidationError(parentError);
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var normalizedDescription = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        var normalizedDeadline = request.DeadlineUtc?.ToUniversalTime();

        RecordChanges(issue, userId, request, normalizedTitle, normalizedDescription, assigneeId, normalizedDeadline, now);

        issue.Type = request.Type;
        issue.Title = normalizedTitle;
        issue.Description = normalizedDescription;
        issue.Status = request.Status;
        issue.Priority = request.Priority;
        issue.AssigneeUserId = assigneeId;
        issue.ParentIssueId = request.ParentIssueId;
        issue.DeadlineUtc = normalizedDeadline;
        issue.StoryPoints = request.StoryPoints;
        issue.Version += 1;
        issue.UpdatedAtUtc = now;

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ProjectOperationResult<IssueDto>.Conflict("The issue was modified by another user. Refresh and try again.");
        }

        return await GetIssueByIdAsync(projectId, issue.Id, userId, cancellationToken);
    }

    public async Task<ProjectOperationResult<IssueDto>> ArchiveIssueAsync(
        int projectId,
        int issueId,
        string userId,
        int? expectedVersion = null,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<IssueDto>.NotFound();
        }

        if (!_authorizationService.HasRoleAtLeast(access.Role, ProjectRole.Member))
        {
            return ProjectOperationResult<IssueDto>.Forbidden("Viewers cannot archive issues.");
        }

        if (access.Status == ProjectStatus.Archived)
        {
            return ProjectOperationResult<IssueDto>.Conflict("Archived projects cannot be modified.");
        }

        var issue = await _dbContext.Issues
            .FirstOrDefaultAsync(i => i.ProjectId == projectId && i.Id == issueId, cancellationToken);

        if (issue is null)
        {
            return ProjectOperationResult<IssueDto>.NotFound("Issue was not found.");
        }

        if (expectedVersion.HasValue && expectedVersion.Value != issue.Version)
        {
            return ProjectOperationResult<IssueDto>.Conflict("The issue was modified by another user. Refresh and try again.");
        }

        if (!issue.IsArchived)
        {
            var now = _timeProvider.GetUtcNow().UtcDateTime;
            issue.IsArchived = true;
            issue.ArchivedAtUtc = now;
            issue.Version += 1;
            issue.UpdatedAtUtc = now;
            _historyWriter.RecordAction(issue, userId, "Archived", now);

            try
            {
                await _dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                return ProjectOperationResult<IssueDto>.Conflict("The issue was modified by another user. Refresh and try again.");
            }
        }

        return await GetIssueByIdAsync(projectId, issue.Id, userId, cancellationToken);
    }

    private void RecordChanges(
        Issue issue,
        string actorUserId,
        UpdateIssueRequest request,
        string newTitle,
        string? newDescription,
        string? newAssigneeId,
        DateTime? newDeadline,
        DateTime now)
    {
        if (issue.Type != request.Type)
        {
            _historyWriter.RecordFieldChange(issue, actorUserId, "Updated", nameof(Issue.Type), issue.Type.ToString(), request.Type.ToString(), now);
        }

        if (!string.Equals(issue.Title, newTitle, StringComparison.Ordinal))
        {
            _historyWriter.RecordFieldChange(issue, actorUserId, "Updated", nameof(Issue.Title), issue.Title, newTitle, now);
        }

        if (!string.Equals(issue.Description, newDescription, StringComparison.Ordinal))
        {
            _historyWriter.RecordFieldChange(issue, actorUserId, "Updated", nameof(Issue.Description), issue.Description, newDescription, now);
        }

        if (issue.Status != request.Status)
        {
            _historyWriter.RecordFieldChange(issue, actorUserId, "StatusChanged", nameof(Issue.Status), issue.Status.ToString(), request.Status.ToString(), now);
        }

        if (issue.Priority != request.Priority)
        {
            _historyWriter.RecordFieldChange(issue, actorUserId, "Updated", nameof(Issue.Priority), issue.Priority.ToString(), request.Priority.ToString(), now);
        }

        if (!string.Equals(issue.AssigneeUserId, newAssigneeId, StringComparison.Ordinal))
        {
            var action = newAssigneeId is null ? "Unassigned" : "Assigned";
            _historyWriter.RecordFieldChange(issue, actorUserId, action, nameof(Issue.AssigneeUserId), issue.AssigneeUserId, newAssigneeId, now);
        }

        if (issue.ParentIssueId != request.ParentIssueId)
        {
            _historyWriter.RecordFieldChange(issue, actorUserId, "Updated", nameof(Issue.ParentIssueId), issue.ParentIssueId?.ToString(), request.ParentIssueId?.ToString(), now);
        }

        if (issue.DeadlineUtc != newDeadline)
        {
            _historyWriter.RecordFieldChange(issue, actorUserId, "Updated", nameof(Issue.DeadlineUtc), issue.DeadlineUtc?.ToString("O"), newDeadline?.ToString("O"), now);
        }

        if (issue.StoryPoints != request.StoryPoints)
        {
            _historyWriter.RecordFieldChange(issue, actorUserId, "Updated", nameof(Issue.StoryPoints), issue.StoryPoints?.ToString(), request.StoryPoints?.ToString(), now);
        }
    }

    private async Task<string?> ValidateParentHierarchyAsync(
        int projectId,
        int? issueId,
        IssueType issueType,
        int? parentIssueId,
        CancellationToken cancellationToken)
    {
        if (!parentIssueId.HasValue)
        {
            return null;
        }

        if (issueId.HasValue && parentIssueId.Value == issueId.Value)
        {
            return "An issue cannot be its own parent.";
        }

        if (issueType == IssueType.Epic)
        {
            return "An Epic cannot have a parent issue.";
        }

        var parent = await _dbContext.Issues
            .AsNoTracking()
            .Where(i => i.Id == parentIssueId.Value)
            .Select(i => new { i.Id, i.ProjectId, i.Type, i.ParentIssueId })
            .FirstOrDefaultAsync(cancellationToken);

        if (parent is null || parent.ProjectId != projectId)
        {
            return "Parent issue must exist within the same project.";
        }

        if (issueType is IssueType.Story or IssueType.Task or IssueType.Bug)
        {
            if (parent.Type != IssueType.Epic)
            {
                return "Stories, Tasks, and Bugs can only have an Epic as their parent.";
            }
        }
        else if (issueType == IssueType.Subtask)
        {
            if (parent.Type is not (IssueType.Story or IssueType.Task or IssueType.Bug))
            {
                return "Subtasks can only belong to a Story, Task, or Bug.";
            }
        }

        // Cycle detection for updates
        if (issueId.HasValue)
        {
            var visited = new HashSet<int> { issueId.Value };
            int? cursor = parent.ParentIssueId;
            while (cursor.HasValue)
            {
                if (!visited.Add(cursor.Value))
                {
                    return "Parent relationship cannot form a cycle.";
                }

                cursor = await _dbContext.Issues
                    .AsNoTracking()
                    .Where(i => i.Id == cursor.Value && i.ProjectId == projectId)
                    .Select(i => i.ParentIssueId)
                    .FirstOrDefaultAsync(cancellationToken);
            }
        }

        return null;
    }

    private static string? NormalizeOptionalId(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public async Task<ProjectOperationResult<ProjectBoardDto>> GetBoardAsync(
        int projectId,
        string userId,
        int? sprintId = null,
        IssueListFilter? filter = null,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<ProjectBoardDto>.NotFound();
        }

        string? sprintName = null;
        SprintStatus? sprintStatus = null;

        if (sprintId.HasValue)
        {
            var sprint = await _dbContext.Sprints
                .AsNoTracking()
                .Where(s => s.Id == sprintId.Value && s.ProjectId == projectId)
                .Select(s => new { s.Name, s.Status })
                .FirstOrDefaultAsync(cancellationToken);

            if (sprint is null)
            {
                return ProjectOperationResult<ProjectBoardDto>.NotFound("Sprint not found.");
            }

            sprintName = sprint.Name;
            sprintStatus = sprint.Status;
        }

        var query = _dbContext.Issues
            .AsNoTracking()
            .Where(issue => issue.ProjectId == projectId);

        if (sprintId.HasValue)
        {
            query = query.Where(issue => issue.SprintId == sprintId.Value);
        }

        if (filter is null || !filter.IncludeArchived)
        {
            query = query.Where(issue => !issue.IsArchived);
        }

        if (filter is not null)
        {
            if (filter.Type.HasValue)
            {
                query = query.Where(issue => issue.Type == filter.Type.Value);
            }

            if (filter.Priority.HasValue)
            {
                query = query.Where(issue => issue.Priority == filter.Priority.Value);
            }

            if (!string.IsNullOrWhiteSpace(filter.AssigneeUserId))
            {
                var assigneeId = filter.AssigneeUserId.Trim();
                query = string.Equals(assigneeId, "unassigned", StringComparison.OrdinalIgnoreCase)
                    ? query.Where(issue => issue.AssigneeUserId == null)
                    : query.Where(issue => issue.AssigneeUserId == assigneeId);
            }

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var term = filter.Search.Trim().ToLowerInvariant();
                query = query.Where(issue =>
                    issue.Title.ToLower().Contains(term) ||
                    issue.Key.ToLower().Contains(term) ||
                    (issue.Description != null && issue.Description.ToLower().Contains(term)));
            }
        }

        var issues = await ProjectIssueQuery(
                query
                    .OrderBy(issue => issue.BacklogOrder)
                    .ThenByDescending(issue => issue.IssueNumber))
            .ToListAsync(cancellationToken);

        var toDo = issues.Where(i => i.Status == IssueStatus.ToDo).ToList();
        var inProgress = issues.Where(i => i.Status == IssueStatus.InProgress).ToList();
        var done = issues.Where(i => i.Status == IssueStatus.Done).ToList();

        return ProjectOperationResult<ProjectBoardDto>.Ok(
            new ProjectBoardDto(projectId, sprintId, sprintName, sprintStatus, toDo, inProgress, done));
    }

    public async Task<ProjectOperationResult<IssueDto>> UpdateIssueStatusAsync(
        int projectId,
        int issueId,
        string userId,
        UpdateIssueStatusRequest request,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<IssueDto>.NotFound();
        }

        if (!_authorizationService.HasRoleAtLeast(access.Role, ProjectRole.Member))
        {
            return ProjectOperationResult<IssueDto>.Forbidden("Viewers cannot update issue status.");
        }

        if (access.Status == ProjectStatus.Archived)
        {
            return ProjectOperationResult<IssueDto>.Conflict("Archived projects are read-only.");
        }

        var issue = await _dbContext.Issues
            .FirstOrDefaultAsync(i => i.Id == issueId && i.ProjectId == projectId, cancellationToken);

        if (issue is null)
        {
            return ProjectOperationResult<IssueDto>.NotFound("Issue not found.");
        }

        if (issue.IsArchived)
        {
            return ProjectOperationResult<IssueDto>.Conflict("Archived issues cannot change status.");
        }

        if (request.Version.HasValue && request.Version.Value != issue.Version)
        {
            return ProjectOperationResult<IssueDto>.Conflict(
                "The issue was modified by another user. Refresh and try again.");
        }

        if (issue.Status != request.Status)
        {
            var now = _timeProvider.GetUtcNow().UtcDateTime;
            var oldStatus = issue.Status;
            issue.Status = request.Status;
            issue.Version += 1;
            issue.UpdatedAtUtc = now;

            _historyWriter.RecordFieldChange(
                issue,
                userId,
                "Updated",
                "Status",
                oldStatus.ToString(),
                request.Status.ToString(),
                now);

            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        return await GetIssueByIdAsync(projectId, issueId, userId, cancellationToken);
    }

    private static IQueryable<IssueDto> ProjectIssueQuery(IQueryable<Issue> query)
    {
        return query.Select(issue => new IssueDto(
            issue.Id,
            issue.ProjectId,
            issue.IssueNumber,
            issue.Key,
            issue.Type,
            issue.Title,
            issue.Description,
            issue.Status,
            issue.Priority,
            issue.ReporterUserId,
            issue.ReporterUser.DisplayName,
            issue.AssigneeUserId,
            issue.AssigneeUser != null ? issue.AssigneeUser.DisplayName : null,
            issue.ParentIssueId,
            issue.ParentIssue != null ? issue.ParentIssue.Key : null,
            issue.DeadlineUtc,
            issue.StoryPoints,
            issue.IsArchived,
            issue.ArchivedAtUtc,
            issue.Version,
            issue.CreatedAtUtc,
            issue.UpdatedAtUtc,
            issue.SprintId,
            issue.BacklogOrder));
    }
}
