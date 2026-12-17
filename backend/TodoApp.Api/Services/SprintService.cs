using Microsoft.EntityFrameworkCore;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;

namespace TodoApp.Api.Services;

/// <summary>
/// Default implementation of <see cref="ISprintService"/> enforcing project membership,
/// role-based authorization, date/state validation, and transactional sprint/backlog operations.
/// </summary>
public sealed class SprintService : ISprintService
{
    private readonly TodoDbContext _dbContext;
    private readonly IProjectAuthorizationService _authorizationService;
    private readonly IIssueHistoryWriter _historyWriter;
    private readonly TimeProvider _timeProvider;

    public SprintService(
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

    public async Task<ProjectOperationResult<BacklogResponseDto>> GetBacklogAsync(
        int projectId,
        string userId,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<BacklogResponseDto>.NotFound();
        }

        var issues = await ProjectToIssueDto(
                _dbContext.Issues
                    .AsNoTracking()
                    .Where(issue => issue.ProjectId == projectId && !issue.IsArchived)
                    .OrderBy(issue => issue.BacklogOrder)
                    .ThenBy(issue => issue.IssueNumber))
            .ToListAsync(cancellationToken);

        var sprints = await _dbContext.Sprints
            .AsNoTracking()
            .Where(s => s.ProjectId == projectId)
            .OrderBy(s => s.Status == SprintStatus.Active ? 0 : s.Status == SprintStatus.Planned ? 1 : 2)
            .ThenByDescending(s => s.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        var backlogIssues = issues.Where(i => i.SprintId == null).ToList();
        var issuesBySprint = issues
            .Where(i => i.SprintId.HasValue)
            .GroupBy(i => i.SprintId!.Value)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<IssueDto>)g.ToList());

        var sprintDtos = sprints.Select(s =>
        {
            var sprintIssues = issuesBySprint.TryGetValue(s.Id, out var list)
                ? list
                : Array.Empty<IssueDto>();
            return new SprintWithIssuesDto(ToSprintDto(s, sprintIssues), sprintIssues);
        }).ToList();

        return ProjectOperationResult<BacklogResponseDto>.Ok(
            new BacklogResponseDto(backlogIssues, sprintDtos));
    }

    public async Task<ProjectOperationResult<IReadOnlyList<SprintDto>>> GetSprintsAsync(
        int projectId,
        string userId,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<IReadOnlyList<SprintDto>>.NotFound();
        }

        var sprints = await _dbContext.Sprints
            .AsNoTracking()
            .Where(s => s.ProjectId == projectId)
            .OrderBy(s => s.Status == SprintStatus.Active ? 0 : s.Status == SprintStatus.Planned ? 1 : 2)
            .ThenByDescending(s => s.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        var counts = await _dbContext.Issues
            .AsNoTracking()
            .Where(i => i.ProjectId == projectId && !i.IsArchived && i.SprintId != null)
            .GroupBy(i => i.SprintId!.Value)
            .Select(g => new
            {
                SprintId = g.Key,
                Total = g.Count(),
                Completed = g.Count(i => i.Status == IssueStatus.Done)
            })
            .ToDictionaryAsync(x => x.SprintId, cancellationToken);

        var result = sprints.Select(s =>
        {
            var total = counts.TryGetValue(s.Id, out var c) ? c.Total : 0;
            var completed = counts.TryGetValue(s.Id, out c) ? c.Completed : 0;
            return ToSprintDto(s, total, completed);
        }).ToList();

        return ProjectOperationResult<IReadOnlyList<SprintDto>>.Ok(result);
    }

    public async Task<ProjectOperationResult<SprintWithIssuesDto>> GetSprintByIdAsync(
        int projectId,
        int sprintId,
        string userId,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<SprintWithIssuesDto>.NotFound();
        }

        var sprint = await _dbContext.Sprints
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.ProjectId == projectId && s.Id == sprintId, cancellationToken);

        if (sprint is null)
        {
            return ProjectOperationResult<SprintWithIssuesDto>.NotFound();
        }

        var issues = await ProjectToIssueDto(
                _dbContext.Issues
                    .AsNoTracking()
                    .Where(i => i.ProjectId == projectId && !i.IsArchived && i.SprintId == sprintId)
                    .OrderBy(i => i.BacklogOrder)
                    .ThenBy(i => i.IssueNumber))
            .ToListAsync(cancellationToken);

        return ProjectOperationResult<SprintWithIssuesDto>.Ok(
            new SprintWithIssuesDto(ToSprintDto(sprint, issues), issues));
    }

    public async Task<ProjectOperationResult<SprintDto>> CreateSprintAsync(
        int projectId,
        string userId,
        CreateSprintRequest request,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<SprintDto>.NotFound();
        }

        if (!_authorizationService.CanManageSettings(access.Role))
        {
            return ProjectOperationResult<SprintDto>.Forbidden("Only project owners and admins can manage sprints.");
        }

        if (access.Status == ProjectStatus.Archived)
        {
            return ProjectOperationResult<SprintDto>.Conflict("Archived projects cannot be modified.");
        }

        var name = request.Name.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            return ProjectOperationResult<SprintDto>.ValidationError("Sprint name is required.");
        }

        if (!ValidateDateRange(request.StartDateUtc, request.EndDateUtc, out var dateError))
        {
            return ProjectOperationResult<SprintDto>.ValidationError(dateError!);
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var sprint = new Sprint
        {
            ProjectId = projectId,
            Name = name,
            Goal = string.IsNullOrWhiteSpace(request.Goal) ? null : request.Goal.Trim(),
            Status = SprintStatus.Planned,
            StartDateUtc = request.StartDateUtc,
            EndDateUtc = request.EndDateUtc,
            Version = 1,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        _dbContext.Sprints.Add(sprint);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return ProjectOperationResult<SprintDto>.Ok(ToSprintDto(sprint, 0, 0));
    }

    public async Task<ProjectOperationResult<SprintDto>> UpdateSprintAsync(
        int projectId,
        int sprintId,
        string userId,
        UpdateSprintRequest request,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<SprintDto>.NotFound();
        }

        if (!_authorizationService.CanManageSettings(access.Role))
        {
            return ProjectOperationResult<SprintDto>.Forbidden("Only project owners and admins can manage sprints.");
        }

        if (access.Status == ProjectStatus.Archived)
        {
            return ProjectOperationResult<SprintDto>.Conflict("Archived projects cannot be modified.");
        }

        var sprint = await _dbContext.Sprints
            .FirstOrDefaultAsync(s => s.ProjectId == projectId && s.Id == sprintId, cancellationToken);

        if (sprint is null)
        {
            return ProjectOperationResult<SprintDto>.NotFound();
        }

        if (sprint.Status == SprintStatus.Completed)
        {
            return ProjectOperationResult<SprintDto>.Conflict("Completed sprints cannot be modified.");
        }

        var name = request.Name.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            return ProjectOperationResult<SprintDto>.ValidationError("Sprint name is required.");
        }

        if (!ValidateDateRange(request.StartDateUtc, request.EndDateUtc, out var dateError))
        {
            return ProjectOperationResult<SprintDto>.ValidationError(dateError!);
        }

        sprint.Name = name;
        sprint.Goal = string.IsNullOrWhiteSpace(request.Goal) ? null : request.Goal.Trim();
        sprint.StartDateUtc = request.StartDateUtc;
        sprint.EndDateUtc = request.EndDateUtc;
        sprint.Version++;
        sprint.UpdatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;

        await _dbContext.SaveChangesAsync(cancellationToken);

        return ProjectOperationResult<SprintDto>.Ok(await BuildSprintDtoAsync(sprint, cancellationToken));
    }

    public async Task<ProjectOperationResult<SprintDto>> StartSprintAsync(
        int projectId,
        int sprintId,
        string userId,
        StartSprintRequest request,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<SprintDto>.NotFound();
        }

        if (!_authorizationService.CanManageSettings(access.Role))
        {
            return ProjectOperationResult<SprintDto>.Forbidden("Only project owners and admins can start sprints.");
        }

        if (access.Status == ProjectStatus.Archived)
        {
            return ProjectOperationResult<SprintDto>.Conflict("Archived projects cannot be modified.");
        }

        var sprint = await _dbContext.Sprints
            .FirstOrDefaultAsync(s => s.ProjectId == projectId && s.Id == sprintId, cancellationToken);

        if (sprint is null)
        {
            return ProjectOperationResult<SprintDto>.NotFound();
        }

        if (sprint.Status != SprintStatus.Planned)
        {
            return ProjectOperationResult<SprintDto>.Conflict("Only planned sprints can be started.");
        }

        var hasActiveSprint = await _dbContext.Sprints
            .AnyAsync(s => s.ProjectId == projectId && s.Status == SprintStatus.Active && s.Id != sprintId, cancellationToken);

        if (hasActiveSprint)
        {
            return ProjectOperationResult<SprintDto>.Conflict("Project already has an active sprint.");
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var startDate = request.StartDateUtc ?? sprint.StartDateUtc ?? now;
        var endDate = request.EndDateUtc ?? sprint.EndDateUtc;

        if (!ValidateDateRange(startDate, endDate, out var dateError))
        {
            return ProjectOperationResult<SprintDto>.ValidationError(dateError!);
        }

        sprint.StartDateUtc = startDate;
        sprint.EndDateUtc = endDate;
        sprint.Status = SprintStatus.Active;
        sprint.StartedAtUtc = now;
        sprint.Version++;
        sprint.UpdatedAtUtc = now;

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return ProjectOperationResult<SprintDto>.Conflict("Project already has an active sprint.");
        }

        return ProjectOperationResult<SprintDto>.Ok(await BuildSprintDtoAsync(sprint, cancellationToken));
    }

    public async Task<ProjectOperationResult<SprintDto>> CompleteSprintAsync(
        int projectId,
        int sprintId,
        string userId,
        CompleteSprintRequest request,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<SprintDto>.NotFound();
        }

        if (!_authorizationService.CanManageSettings(access.Role))
        {
            return ProjectOperationResult<SprintDto>.Forbidden("Only project owners and admins can complete sprints.");
        }

        if (access.Status == ProjectStatus.Archived)
        {
            return ProjectOperationResult<SprintDto>.Conflict("Archived projects cannot be modified.");
        }

        var sprint = await _dbContext.Sprints
            .FirstOrDefaultAsync(s => s.ProjectId == projectId && s.Id == sprintId, cancellationToken);

        if (sprint is null)
        {
            return ProjectOperationResult<SprintDto>.NotFound();
        }

        if (sprint.Status != SprintStatus.Active)
        {
            return ProjectOperationResult<SprintDto>.Conflict("Only active sprints can be completed.");
        }

        if (request.TargetSprintId.HasValue)
        {
            var targetSprint = await _dbContext.Sprints
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    s => s.ProjectId == projectId && s.Id == request.TargetSprintId.Value,
                    cancellationToken);

            if (targetSprint is null || targetSprint.Status != SprintStatus.Planned)
            {
                return ProjectOperationResult<SprintDto>.ValidationError(
                    "Target sprint must be a planned sprint in the same project.");
            }
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;

        await using var transaction = _dbContext.Database.IsRelational()
            ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        var sprintIssues = await _dbContext.Issues
            .Where(i => i.ProjectId == projectId && !i.IsArchived && i.SprintId == sprintId)
            .OrderBy(i => i.BacklogOrder)
            .ThenBy(i => i.IssueNumber)
            .ToListAsync(cancellationToken);

        var unfinishedIssues = sprintIssues.Where(i => i.Status != IssueStatus.Done).ToList();

        if (unfinishedIssues.Count > 0)
        {
            var maxOrder = await _dbContext.Issues
                .Where(i => i.ProjectId == projectId && !i.IsArchived && i.SprintId == request.TargetSprintId)
                .Select(i => (int?)i.BacklogOrder)
                .MaxAsync(cancellationToken) ?? -1;

            foreach (var issue in unfinishedIssues)
            {
                maxOrder++;
                var oldSprintId = issue.SprintId?.ToString();
                var newSprintId = request.TargetSprintId?.ToString();

                issue.SprintId = request.TargetSprintId;
                issue.BacklogOrder = maxOrder;
                issue.Version++;
                issue.UpdatedAtUtc = now;

                _historyWriter.RecordFieldChange(
                    issue,
                    userId,
                    "SprintChanged",
                    "SprintId",
                    oldSprintId,
                    newSprintId,
                    now);
            }
        }

        sprint.Status = SprintStatus.Completed;
        sprint.CompletedAtUtc = now;
        sprint.Version++;
        sprint.UpdatedAtUtc = now;

        await _dbContext.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        var completedCount = sprintIssues.Count(i => i.Status == IssueStatus.Done);
        return ProjectOperationResult<SprintDto>.Ok(ToSprintDto(sprint, completedCount, completedCount));
    }

    public Task<ProjectOperationResult<IReadOnlyList<IssueDto>>> ReorderBacklogAsync(
        int projectId,
        string userId,
        ReorderIssuesRequest request,
        CancellationToken cancellationToken = default)
        => ReorderIssuesInternalAsync(projectId, null, userId, request, cancellationToken);

    public Task<ProjectOperationResult<IReadOnlyList<IssueDto>>> ReorderSprintIssuesAsync(
        int projectId,
        int sprintId,
        string userId,
        ReorderIssuesRequest request,
        CancellationToken cancellationToken = default)
        => ReorderIssuesInternalAsync(projectId, sprintId, userId, request, cancellationToken);

    public async Task<ProjectOperationResult<IssueDto>> MoveIssueToSprintAsync(
        int projectId,
        int issueId,
        string userId,
        MoveIssueToSprintRequest request,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<IssueDto>.NotFound();
        }

        if (!_authorizationService.CanManageSettings(access.Role))
        {
            return ProjectOperationResult<IssueDto>.Forbidden("Only project owners and admins can move issues between sprints and backlog.");
        }

        if (access.Status == ProjectStatus.Archived)
        {
            return ProjectOperationResult<IssueDto>.Conflict("Archived projects cannot be modified.");
        }

        var issue = await _dbContext.Issues
            .FirstOrDefaultAsync(i => i.ProjectId == projectId && i.Id == issueId && !i.IsArchived, cancellationToken);

        if (issue is null)
        {
            return ProjectOperationResult<IssueDto>.NotFound();
        }

        if (request.SprintId.HasValue)
        {
            var targetSprint = await _dbContext.Sprints
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.ProjectId == projectId && s.Id == request.SprintId.Value, cancellationToken);

            if (targetSprint is null)
            {
                return ProjectOperationResult<IssueDto>.ValidationError("Target sprint does not belong to this project.");
            }

            if (targetSprint.Status == SprintStatus.Completed)
            {
                return ProjectOperationResult<IssueDto>.Conflict("Cannot move issues into a completed sprint.");
            }
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var oldSprintId = issue.SprintId;

        var maxOrder = await _dbContext.Issues
            .Where(i => i.ProjectId == projectId && !i.IsArchived && i.SprintId == request.SprintId && i.Id != issueId)
            .Select(i => (int?)i.BacklogOrder)
            .MaxAsync(cancellationToken) ?? -1;

        issue.SprintId = request.SprintId;
        issue.BacklogOrder = request.TargetOrder ?? (maxOrder + 1);
        issue.Version++;
        issue.UpdatedAtUtc = now;

        if (oldSprintId != request.SprintId)
        {
            _historyWriter.RecordFieldChange(
                issue,
                userId,
                "SprintChanged",
                "SprintId",
                oldSprintId?.ToString(),
                request.SprintId?.ToString(),
                now);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        var dto = await ProjectToIssueDto(
                _dbContext.Issues
                    .AsNoTracking()
                    .Where(i => i.ProjectId == projectId && !i.IsArchived && i.Id == issueId))
            .FirstAsync(cancellationToken);

        return ProjectOperationResult<IssueDto>.Ok(dto);
    }

    private async Task<ProjectOperationResult<IReadOnlyList<IssueDto>>> ReorderIssuesInternalAsync(
        int projectId,
        int? sprintId,
        string userId,
        ReorderIssuesRequest request,
        CancellationToken cancellationToken)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<IReadOnlyList<IssueDto>>.NotFound();
        }

        if (!_authorizationService.CanManageSettings(access.Role))
        {
            return ProjectOperationResult<IReadOnlyList<IssueDto>>.Forbidden("Only project owners and admins can reorder issues.");
        }

        if (access.Status == ProjectStatus.Archived)
        {
            return ProjectOperationResult<IReadOnlyList<IssueDto>>.Conflict("Archived projects cannot be modified.");
        }

        if (sprintId.HasValue)
        {
            var sprint = await _dbContext.Sprints
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.ProjectId == projectId && s.Id == sprintId.Value, cancellationToken);

            if (sprint is null)
            {
                return ProjectOperationResult<IReadOnlyList<IssueDto>>.NotFound();
            }

            if (sprint.Status == SprintStatus.Completed)
            {
                return ProjectOperationResult<IReadOnlyList<IssueDto>>.Conflict("Cannot reorder issues in a completed sprint.");
            }
        }

        var orderedIds = request.OrderedIssueIds;
        if (orderedIds.Distinct().Count() != orderedIds.Count)
        {
            return ProjectOperationResult<IReadOnlyList<IssueDto>>.ValidationError("Ordered issue IDs must be unique.");
        }

        var containerIssues = await _dbContext.Issues
            .Where(i => i.ProjectId == projectId && !i.IsArchived && i.SprintId == sprintId)
            .ToListAsync(cancellationToken);

        var containerMap = containerIssues.ToDictionary(i => i.Id);
        if (orderedIds.Any(id => !containerMap.ContainsKey(id)))
        {
            return ProjectOperationResult<IReadOnlyList<IssueDto>>.ValidationError(
                "All ordered issues must belong to the target project and container.");
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var orderIndex = 0;

        foreach (var id in orderedIds)
        {
            var issue = containerMap[id];
            if (issue.BacklogOrder != orderIndex)
            {
                issue.BacklogOrder = orderIndex;
                issue.UpdatedAtUtc = now;
            }
            orderIndex++;
        }

        foreach (var remaining in containerIssues
            .Where(i => !orderedIds.Contains(i.Id))
            .OrderBy(i => i.BacklogOrder)
            .ThenBy(i => i.IssueNumber))
        {
            if (remaining.BacklogOrder != orderIndex)
            {
                remaining.BacklogOrder = orderIndex;
                remaining.UpdatedAtUtc = now;
            }
            orderIndex++;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        var updatedDtos = await ProjectToIssueDto(
                _dbContext.Issues
                    .AsNoTracking()
                    .Where(i => i.ProjectId == projectId && !i.IsArchived && i.SprintId == sprintId)
                    .OrderBy(i => i.BacklogOrder)
                    .ThenBy(i => i.IssueNumber))
            .ToListAsync(cancellationToken);

        return ProjectOperationResult<IReadOnlyList<IssueDto>>.Ok(updatedDtos);
    }

    private static IQueryable<IssueDto> ProjectToIssueDto(IQueryable<Issue> query)
    {
        return query
            .Select(issue => new IssueDto(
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

    private async Task<SprintDto> BuildSprintDtoAsync(Sprint sprint, CancellationToken cancellationToken)
    {
        var counts = await _dbContext.Issues
            .AsNoTracking()
            .Where(i => i.ProjectId == sprint.ProjectId && !i.IsArchived && i.SprintId == sprint.Id)
            .GroupBy(i => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Completed = g.Count(i => i.Status == IssueStatus.Done)
            })
            .FirstOrDefaultAsync(cancellationToken);

        return ToSprintDto(sprint, counts?.Total ?? 0, counts?.Completed ?? 0);
    }

    private static SprintDto ToSprintDto(Sprint sprint, IReadOnlyList<IssueDto> issues)
    {
        var completed = issues.Count(i => i.Status == IssueStatus.Done);
        return ToSprintDto(sprint, issues.Count, completed);
    }

    private static SprintDto ToSprintDto(Sprint sprint, int totalIssues, int completedIssues)
    {
        return new SprintDto(
            sprint.Id,
            sprint.ProjectId,
            sprint.Name,
            sprint.Goal,
            sprint.Status,
            sprint.StartDateUtc,
            sprint.EndDateUtc,
            sprint.StartedAtUtc,
            sprint.CompletedAtUtc,
            sprint.Version,
            sprint.CreatedAtUtc,
            sprint.UpdatedAtUtc,
            totalIssues,
            completedIssues);
    }

    private static bool ValidateDateRange(DateTime? startDateUtc, DateTime? endDateUtc, out string? error)
    {
        if (startDateUtc.HasValue && endDateUtc.HasValue && endDateUtc.Value <= startDateUtc.Value)
        {
            error = "End date must be after start date.";
            return false;
        }

        error = null;
        return true;
    }
}
