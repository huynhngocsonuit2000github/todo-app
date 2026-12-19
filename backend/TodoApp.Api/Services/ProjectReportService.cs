using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;

namespace TodoApp.Api.Services;

/// <summary>
/// Default implementation of <see cref="IProjectReportService"/> enforcing project membership,
/// cross-project filter validation, archived issue exclusion from active workload, and historical sprint scope preservation.
/// </summary>
public sealed class ProjectReportService : IProjectReportService
{
    private const string UnassignedFilterValue = "unassigned";

    private readonly TodoDbContext _dbContext;
    private readonly IProjectAuthorizationService _authorizationService;
    private readonly TimeProvider _timeProvider;

    public ProjectReportService(
        TodoDbContext dbContext,
        IProjectAuthorizationService authorizationService,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _authorizationService = authorizationService ?? throw new ArgumentNullException(nameof(authorizationService));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<ProjectOperationResult<ProjectDashboardReportDto>> GetDashboardAsync(
        int projectId,
        string userId,
        int? sprintId = null,
        string? assigneeUserId = null,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<ProjectDashboardReportDto>.NotFound("Project was not found.");
        }

        var project = await _dbContext.Projects
            .AsNoTracking()
            .Where(p => p.Id == projectId)
            .Select(p => new { p.Id, p.Key, p.Name, p.Status })
            .FirstOrDefaultAsync(cancellationToken);

        if (project is null)
        {
            return ProjectOperationResult<ProjectDashboardReportDto>.NotFound("Project was not found.");
        }

        var members = await LoadProjectMembersAsync(projectId, cancellationToken);
        var normalizedAssigneeFilter = NormalizeAssigneeFilter(assigneeUserId, members, out var assigneeError);
        if (assigneeError is not null)
        {
            return ProjectOperationResult<ProjectDashboardReportDto>.ValidationError(assigneeError);
        }

        var sprints = await LoadProjectSprintsAsync(projectId, cancellationToken);
        Sprint? selectedSprintEntity = null;
        if (sprintId.HasValue)
        {
            selectedSprintEntity = sprints.FirstOrDefault(s => s.Id == sprintId.Value);
            if (selectedSprintEntity is null)
            {
                return ProjectOperationResult<ProjectDashboardReportDto>.NotFound("Sprint was not found.");
            }
        }

        var allIssues = await LoadProjectIssuesAsync(projectId, cancellationToken);
        var historyRows = sprints.Any(s => s.Status == SprintStatus.Completed)
            ? await LoadSprintAuditHistoryAsync(projectId, cancellationToken)
            : Array.Empty<HistoryRow>();

        var projectProgress = ComputeProjectProgress(allIssues);
        var sprintReports = sprints
            .Select(sprint => ComputeSprintReport(sprint, allIssues, historyRows))
            .ToList();

        var activeSprintId = sprints.FirstOrDefault(s => s.Status == SprintStatus.Active)?.Id;
        var selectedSprintReport = selectedSprintEntity is not null
            ? sprintReports.First(r => r.SprintId == selectedSprintEntity.Id)
            : null;

        var workload = ComputeWorkload(
            projectId,
            selectedSprintEntity,
            normalizedAssigneeFilter,
            members,
            allIssues);

        var computedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;

        return ProjectOperationResult<ProjectDashboardReportDto>.Ok(
            new ProjectDashboardReportDto(
                ProjectId: project.Id,
                ProjectKey: project.Key,
                ProjectName: project.Name,
                ProjectStatus: project.Status,
                CurrentUserRole: access.Role,
                MemberCount: members.Count,
                ActiveSprintId: activeSprintId,
                SelectedSprintId: selectedSprintEntity?.Id,
                SelectedAssigneeUserId: normalizedAssigneeFilter,
                ProjectProgress: projectProgress,
                Sprints: sprintReports,
                SelectedSprint: selectedSprintReport,
                Workload: workload,
                ComputedAtUtc: computedAtUtc));
    }

    public async Task<ProjectOperationResult<SprintProgressReportDto>> GetSprintReportAsync(
        int projectId,
        int sprintId,
        string userId,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<SprintProgressReportDto>.NotFound("Project was not found.");
        }

        var sprint = await _dbContext.Sprints
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.ProjectId == projectId && s.Id == sprintId, cancellationToken);

        if (sprint is null)
        {
            return ProjectOperationResult<SprintProgressReportDto>.NotFound("Sprint was not found.");
        }

        var allIssues = await LoadProjectIssuesAsync(projectId, cancellationToken);
        var historyRows = sprint.Status == SprintStatus.Completed
            ? await LoadSprintAuditHistoryAsync(projectId, cancellationToken)
            : Array.Empty<HistoryRow>();

        var report = ComputeSprintReport(sprint, allIssues, historyRows);
        return ProjectOperationResult<SprintProgressReportDto>.Ok(report);
    }

    public async Task<ProjectOperationResult<ProjectWorkloadSummaryDto>> GetWorkloadAsync(
        int projectId,
        string userId,
        int? sprintId = null,
        string? assigneeUserId = null,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<ProjectWorkloadSummaryDto>.NotFound("Project was not found.");
        }

        var members = await LoadProjectMembersAsync(projectId, cancellationToken);
        var normalizedAssigneeFilter = NormalizeAssigneeFilter(assigneeUserId, members, out var assigneeError);
        if (assigneeError is not null)
        {
            return ProjectOperationResult<ProjectWorkloadSummaryDto>.ValidationError(assigneeError);
        }

        Sprint? selectedSprint = null;
        if (sprintId.HasValue)
        {
            selectedSprint = await _dbContext.Sprints
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.ProjectId == projectId && s.Id == sprintId.Value, cancellationToken);

            if (selectedSprint is null)
            {
                return ProjectOperationResult<ProjectWorkloadSummaryDto>.NotFound("Sprint was not found.");
            }
        }

        var allIssues = await LoadProjectIssuesAsync(projectId, cancellationToken);
        var workload = ComputeWorkload(
            projectId,
            selectedSprint,
            normalizedAssigneeFilter,
            members,
            allIssues);

        return ProjectOperationResult<ProjectWorkloadSummaryDto>.Ok(workload);
    }

    private async Task<List<MemberRow>> LoadProjectMembersAsync(
        int projectId,
        CancellationToken cancellationToken)
    {
        return await _dbContext.ProjectMembers
            .AsNoTracking()
            .Where(m => m.ProjectId == projectId)
            .Select(m => new MemberRow(
                m.UserId,
                m.User.DisplayName,
                m.User.Email ?? string.Empty,
                m.Role))
            .ToListAsync(cancellationToken);
    }

    private async Task<List<Sprint>> LoadProjectSprintsAsync(
        int projectId,
        CancellationToken cancellationToken)
    {
        return await _dbContext.Sprints
            .AsNoTracking()
            .Where(s => s.ProjectId == projectId)
            .OrderBy(s => s.Status == SprintStatus.Active ? 0 : s.Status == SprintStatus.Planned ? 1 : 2)
            .ThenByDescending(s => s.CreatedAtUtc)
            .ToListAsync(cancellationToken);
    }

    private async Task<List<IssueRow>> LoadProjectIssuesAsync(
        int projectId,
        CancellationToken cancellationToken)
    {
        return await _dbContext.Issues
            .AsNoTracking()
            .Where(i => i.ProjectId == projectId)
            .Select(i => new IssueRow(
                i.Id,
                i.Type,
                i.Status,
                i.AssigneeUserId,
                i.StoryPoints,
                i.SprintId,
                i.IsArchived,
                i.ArchivedAtUtc))
            .ToListAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<HistoryRow>> LoadSprintAuditHistoryAsync(
        int projectId,
        CancellationToken cancellationToken)
    {
        return await _dbContext.IssueHistory
            .AsNoTracking()
            .Where(h =>
                h.ProjectId == projectId &&
                (h.FieldName == "SprintId" ||
                 h.FieldName == nameof(Issue.Status) ||
                 h.FieldName == nameof(Issue.StoryPoints)))
            .OrderBy(h => h.OccurredAtUtc)
            .ThenBy(h => h.Id)
            .Select(h => new HistoryRow(
                h.Id,
                h.IssueId,
                h.Action,
                h.FieldName,
                h.OldValue,
                h.NewValue,
                h.OccurredAtUtc))
            .ToListAsync(cancellationToken);
    }

    private static string? NormalizeAssigneeFilter(
        string? rawAssigneeUserId,
        IReadOnlyList<MemberRow> members,
        out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(rawAssigneeUserId))
        {
            return null;
        }

        var trimmed = rawAssigneeUserId.Trim();
        if (string.Equals(trimmed, UnassignedFilterValue, StringComparison.OrdinalIgnoreCase))
        {
            return UnassignedFilterValue;
        }

        var isMember = members.Any(m => string.Equals(m.UserId, trimmed, StringComparison.Ordinal));
        if (!isMember)
        {
            error = "Assignee filter must reference an active member of this project or 'unassigned'.";
            return null;
        }

        return trimmed;
    }

    private static ProjectProgressMetricsDto ComputeProjectProgress(IReadOnlyList<IssueRow> allIssues)
    {
        var archivedCount = 0;
        var toDoCount = 0;
        var inProgressCount = 0;
        var doneCount = 0;
        var backlogCount = 0;
        var unassignedCount = 0;
        var totalStoryPoints = 0;
        var completedStoryPoints = 0;
        var estimatedCount = 0;
        var unestimatedCount = 0;
        var epicCount = 0;
        var storyCount = 0;
        var taskCount = 0;
        var bugCount = 0;
        var subtaskCount = 0;

        foreach (var issue in allIssues)
        {
            if (issue.IsArchived)
            {
                archivedCount++;
                continue;
            }

            switch (issue.Status)
            {
                case IssueStatus.ToDo:
                    toDoCount++;
                    break;
                case IssueStatus.InProgress:
                    inProgressCount++;
                    break;
                case IssueStatus.Done:
                    doneCount++;
                    break;
            }

            if (!issue.SprintId.HasValue)
            {
                backlogCount++;
            }

            if (string.IsNullOrEmpty(issue.AssigneeUserId))
            {
                unassignedCount++;
            }

            if (issue.StoryPoints.HasValue)
            {
                var points = Math.Max(0, issue.StoryPoints.Value);
                estimatedCount++;
                totalStoryPoints += points;
                if (issue.Status == IssueStatus.Done)
                {
                    completedStoryPoints += points;
                }
            }
            else
            {
                unestimatedCount++;
            }

            switch (issue.Type)
            {
                case IssueType.Epic:
                    epicCount++;
                    break;
                case IssueType.Story:
                    storyCount++;
                    break;
                case IssueType.Task:
                    taskCount++;
                    break;
                case IssueType.Bug:
                    bugCount++;
                    break;
                case IssueType.Subtask:
                    subtaskCount++;
                    break;
            }
        }

        var totalIssueCount = toDoCount + inProgressCount + doneCount;
        var openIssueCount = toDoCount + inProgressCount;
        var remainingStoryPoints = totalStoryPoints - completedStoryPoints;

        return new ProjectProgressMetricsDto(
            TotalIssueCount: totalIssueCount,
            ToDoCount: toDoCount,
            InProgressCount: inProgressCount,
            DoneCount: doneCount,
            OpenIssueCount: openIssueCount,
            CompletedIssueCount: doneCount,
            ArchivedIssueCount: archivedCount,
            BacklogIssueCount: backlogCount,
            UnassignedIssueCount: unassignedCount,
            CompletionRate: TodoDeadlineConventions.ComputeCompletionRate(doneCount, totalIssueCount),
            TotalStoryPoints: totalStoryPoints,
            CompletedStoryPoints: completedStoryPoints,
            RemainingStoryPoints: remainingStoryPoints,
            StoryPointCompletionRate: TodoDeadlineConventions.ComputeCompletionRate(completedStoryPoints, totalStoryPoints),
            EstimatedIssueCount: estimatedCount,
            UnestimatedIssueCount: unestimatedCount,
            EpicCount: epicCount,
            StoryCount: storyCount,
            TaskCount: taskCount,
            BugCount: bugCount,
            SubtaskCount: subtaskCount);
    }

    private static SprintProgressReportDto ComputeSprintReport(
        Sprint sprint,
        IReadOnlyList<IssueRow> allIssues,
        IReadOnlyList<HistoryRow> historyRows)
    {
        if (sprint.Status != SprintStatus.Completed)
        {
            var activeSprintIssues = allIssues
                .Where(i => !i.IsArchived && i.SprintId == sprint.Id)
                .Select(i => new SprintIssueMetric(i.Status, i.StoryPoints.HasValue ? Math.Max(0, i.StoryPoints.Value) : (int?)null))
                .ToList();

            return BuildSprintReportDto(sprint, isHistoricalScope: false, rolledOverIssueCount: 0, activeSprintIssues);
        }

        var completedAtUtc = sprint.CompletedAtUtc.HasValue
            ? TodoDeadlineConventions.NormalizeToUtc(sprint.CompletedAtUtc.Value)
            : (DateTime?)null;

        var issueById = allIssues.ToDictionary(i => i.Id);
        var historyByIssue = historyRows
            .GroupBy(h => h.IssueId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<HistoryRow>)g.ToList());

        var metrics = new List<SprintIssueMetric>();
        var includedIssueIds = new HashSet<int>();

        // 1. Issues still associated with the completed sprint (preserving issues archived after completion).
        foreach (var issue in allIssues.Where(i => i.SprintId == sprint.Id))
        {
            if (issue.IsArchived)
            {
                if (!completedAtUtc.HasValue || !issue.ArchivedAtUtc.HasValue)
                {
                    continue;
                }

                if (TodoDeadlineConventions.NormalizeToUtc(issue.ArchivedAtUtc.Value) <= completedAtUtc.Value)
                {
                    continue;
                }
            }

            includedIssueIds.Add(issue.Id);
            var status = ResolveHistoricalStatus(issue, historyByIssue, completedAtUtc, afterHistoryId: null, wasRolledOver: false);
            var storyPoints = ResolveHistoricalStoryPoints(issue, historyByIssue, completedAtUtc, afterHistoryId: null);
            metrics.Add(new SprintIssueMetric(status, storyPoints));
        }

        // 2. Unfinished issues rolled over out of this sprint when it completed.
        var rolledOverCount = 0;
        if (completedAtUtc.HasValue)
        {
            var sprintIdToken = sprint.Id.ToString(CultureInfo.InvariantCulture);
            var rolloverEntries = historyRows
                .Where(h =>
                    string.Equals(h.Action, "SprintChanged", StringComparison.Ordinal) &&
                    string.Equals(h.FieldName, "SprintId", StringComparison.Ordinal) &&
                    string.Equals(h.OldValue, sprintIdToken, StringComparison.Ordinal) &&
                    Math.Abs((TodoDeadlineConventions.NormalizeToUtc(h.OccurredAtUtc) - completedAtUtc.Value).TotalSeconds) <= 1.0)
                .GroupBy(h => h.IssueId)
                .Select(g => g.OrderBy(h => h.Id).First());

            foreach (var rollover in rolloverEntries)
            {
                if (!includedIssueIds.Add(rollover.IssueId) || !issueById.TryGetValue(rollover.IssueId, out var issue))
                {
                    continue;
                }

                rolledOverCount++;
                var status = ResolveHistoricalStatus(issue, historyByIssue, completedAtUtc, afterHistoryId: rollover.Id, wasRolledOver: true);
                var storyPoints = ResolveHistoricalStoryPoints(issue, historyByIssue, completedAtUtc, afterHistoryId: rollover.Id);
                metrics.Add(new SprintIssueMetric(status, storyPoints));
            }
        }

        return BuildSprintReportDto(sprint, isHistoricalScope: true, rolledOverIssueCount: rolledOverCount, metrics);
    }

    private static SprintProgressReportDto BuildSprintReportDto(
        Sprint sprint,
        bool isHistoricalScope,
        int rolledOverIssueCount,
        IReadOnlyList<SprintIssueMetric> items)
    {
        var toDoCount = 0;
        var inProgressCount = 0;
        var doneCount = 0;
        var totalStoryPoints = 0;
        var completedStoryPoints = 0;
        var estimatedCount = 0;
        var unestimatedCount = 0;

        foreach (var item in items)
        {
            switch (item.Status)
            {
                case IssueStatus.ToDo:
                    toDoCount++;
                    break;
                case IssueStatus.InProgress:
                    inProgressCount++;
                    break;
                case IssueStatus.Done:
                    doneCount++;
                    break;
            }

            if (item.StoryPoints.HasValue)
            {
                var points = Math.Max(0, item.StoryPoints.Value);
                estimatedCount++;
                totalStoryPoints += points;
                if (item.Status == IssueStatus.Done)
                {
                    completedStoryPoints += points;
                }
            }
            else
            {
                unestimatedCount++;
            }
        }

        var totalIssueCount = toDoCount + inProgressCount + doneCount;
        var openIssueCount = toDoCount + inProgressCount;
        var remainingStoryPoints = totalStoryPoints - completedStoryPoints;

        return new SprintProgressReportDto(
            SprintId: sprint.Id,
            ProjectId: sprint.ProjectId,
            Name: sprint.Name,
            Goal: sprint.Goal,
            Status: sprint.Status,
            StartDateUtc: sprint.StartDateUtc,
            EndDateUtc: sprint.EndDateUtc,
            StartedAtUtc: sprint.StartedAtUtc,
            CompletedAtUtc: sprint.CompletedAtUtc,
            IsHistoricalScope: isHistoricalScope,
            TotalIssueCount: totalIssueCount,
            ToDoCount: toDoCount,
            InProgressCount: inProgressCount,
            DoneCount: doneCount,
            OpenIssueCount: openIssueCount,
            CompletedIssueCount: doneCount,
            RolledOverIssueCount: rolledOverIssueCount,
            CompletionRate: TodoDeadlineConventions.ComputeCompletionRate(doneCount, totalIssueCount),
            TotalStoryPoints: totalStoryPoints,
            CompletedStoryPoints: completedStoryPoints,
            RemainingStoryPoints: remainingStoryPoints,
            StoryPointCompletionRate: TodoDeadlineConventions.ComputeCompletionRate(completedStoryPoints, totalStoryPoints),
            EstimatedIssueCount: estimatedCount,
            UnestimatedIssueCount: unestimatedCount);
    }

    private static IssueStatus ResolveHistoricalStatus(
        IssueRow issue,
        IReadOnlyDictionary<int, IReadOnlyList<HistoryRow>> historyByIssue,
        DateTime? completedAtUtc,
        int? afterHistoryId,
        bool wasRolledOver)
    {
        var resolvedStatus = issue.Status;

        if (completedAtUtc.HasValue && historyByIssue.TryGetValue(issue.Id, out var entries))
        {
            var firstStatusChangeAfterCompletion = entries.FirstOrDefault(h =>
                string.Equals(h.FieldName, nameof(Issue.Status), StringComparison.Ordinal) &&
                IsAfterCompletion(h, completedAtUtc.Value, afterHistoryId));

            if (firstStatusChangeAfterCompletion is not null &&
                Enum.TryParse<IssueStatus>(firstStatusChangeAfterCompletion.OldValue, ignoreCase: true, out var parsedStatus))
            {
                resolvedStatus = parsedStatus;
            }
        }

        // CompleteSprintAsync only rolls over unfinished issues; guard against manual DB edits.
        if (wasRolledOver && resolvedStatus == IssueStatus.Done)
        {
            return IssueStatus.ToDo;
        }

        return resolvedStatus;
    }

    private static int? ResolveHistoricalStoryPoints(
        IssueRow issue,
        IReadOnlyDictionary<int, IReadOnlyList<HistoryRow>> historyByIssue,
        DateTime? completedAtUtc,
        int? afterHistoryId)
    {
        if (completedAtUtc.HasValue && historyByIssue.TryGetValue(issue.Id, out var entries))
        {
            var firstPointsChangeAfterCompletion = entries.FirstOrDefault(h =>
                string.Equals(h.FieldName, nameof(Issue.StoryPoints), StringComparison.Ordinal) &&
                IsAfterCompletion(h, completedAtUtc.Value, afterHistoryId));

            if (firstPointsChangeAfterCompletion is not null)
            {
                if (string.IsNullOrWhiteSpace(firstPointsChangeAfterCompletion.OldValue))
                {
                    return null;
                }

                if (int.TryParse(
                        firstPointsChangeAfterCompletion.OldValue,
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out var parsedPoints))
                {
                    return Math.Max(0, parsedPoints);
                }
            }
        }

        return issue.StoryPoints.HasValue ? Math.Max(0, issue.StoryPoints.Value) : (int?)null;
    }

    private static bool IsAfterCompletion(HistoryRow entry, DateTime completedAtUtc, int? afterHistoryId)
    {
        var occurredUtc = TodoDeadlineConventions.NormalizeToUtc(entry.OccurredAtUtc);
        if (occurredUtc > completedAtUtc)
        {
            return true;
        }

        return afterHistoryId.HasValue && occurredUtc == completedAtUtc && entry.Id > afterHistoryId.Value;
    }

    private static ProjectWorkloadSummaryDto ComputeWorkload(
        int projectId,
        Sprint? sprintScope,
        string? assigneeFilter,
        IReadOnlyList<MemberRow> members,
        IReadOnlyList<IssueRow> allIssues)
    {
        // Active workload strictly excludes archived issues.
        var scopedIssues = allIssues.Where(i => !i.IsArchived);
        if (sprintScope is not null)
        {
            scopedIssues = scopedIssues.Where(i => i.SprintId == sprintScope.Id);
        }

        var memberBuckets = members.ToDictionary(
            m => m.UserId,
            m => new WorkloadAccumulator(),
            StringComparer.Ordinal);
        var unassignedBucket = new WorkloadAccumulator();

        foreach (var issue in scopedIssues)
        {
            if (!string.IsNullOrEmpty(issue.AssigneeUserId) &&
                memberBuckets.TryGetValue(issue.AssigneeUserId, out var memberBucket))
            {
                memberBucket.Add(issue.Status, issue.StoryPoints);
            }
            else if (issue.Status != IssueStatus.Done || string.IsNullOrEmpty(issue.AssigneeUserId))
            {
                unassignedBucket.Add(issue.Status, issue.StoryPoints);
            }
        }

        var includedMembers = assigneeFilter switch
        {
            null => members,
            UnassignedFilterValue => Array.Empty<MemberRow>(),
            _ => members.Where(m => string.Equals(m.UserId, assigneeFilter, StringComparison.Ordinal)).ToList()
        };

        var includeUnassigned = assigneeFilter is null ||
            string.Equals(assigneeFilter, UnassignedFilterValue, StringComparison.Ordinal);

        var totalOpenIssueCount = includedMembers.Sum(m => memberBuckets[m.UserId].OpenIssueCount) +
            (includeUnassigned ? unassignedBucket.OpenIssueCount : 0);
        var totalOpenStoryPoints = includedMembers.Sum(m => memberBuckets[m.UserId].OpenStoryPoints) +
            (includeUnassigned ? unassignedBucket.OpenStoryPoints : 0);
        var totalEstimatedOpenIssueCount = includedMembers.Sum(m => memberBuckets[m.UserId].EstimatedOpenIssueCount) +
            (includeUnassigned ? unassignedBucket.EstimatedOpenIssueCount : 0);
        var totalUnestimatedOpenIssueCount = includedMembers.Sum(m => memberBuckets[m.UserId].UnestimatedOpenIssueCount) +
            (includeUnassigned ? unassignedBucket.UnestimatedOpenIssueCount : 0);

        var memberDtos = includedMembers
            .Select(m =>
            {
                var bucket = memberBuckets[m.UserId];
                return new MemberWorkloadDto(
                    UserId: m.UserId,
                    DisplayName: m.DisplayName,
                    Email: m.Email,
                    Role: m.Role,
                    OpenIssueCount: bucket.OpenIssueCount,
                    ToDoCount: bucket.ToDoCount,
                    InProgressCount: bucket.InProgressCount,
                    DoneIssueCount: bucket.DoneIssueCount,
                    OpenStoryPoints: bucket.OpenStoryPoints,
                    EstimatedOpenIssueCount: bucket.EstimatedOpenIssueCount,
                    UnestimatedOpenIssueCount: bucket.UnestimatedOpenIssueCount,
                    OpenIssueShareRate: TodoDeadlineConventions.ComputeCompletionRate(bucket.OpenIssueCount, totalOpenIssueCount),
                    OpenStoryPointShareRate: TodoDeadlineConventions.ComputeCompletionRate(bucket.OpenStoryPoints, totalOpenStoryPoints));
            })
            .OrderByDescending(m => m.OpenIssueCount)
            .ThenByDescending(m => m.OpenStoryPoints)
            .ThenBy(m => m.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(m => m.Email, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var unassignedDto = includeUnassigned
            ? new UnassignedWorkloadDto(
                OpenIssueCount: unassignedBucket.OpenIssueCount,
                ToDoCount: unassignedBucket.ToDoCount,
                InProgressCount: unassignedBucket.InProgressCount,
                DoneIssueCount: unassignedBucket.DoneIssueCount,
                OpenStoryPoints: unassignedBucket.OpenStoryPoints,
                EstimatedOpenIssueCount: unassignedBucket.EstimatedOpenIssueCount,
                UnestimatedOpenIssueCount: unassignedBucket.UnestimatedOpenIssueCount,
                OpenIssueShareRate: TodoDeadlineConventions.ComputeCompletionRate(unassignedBucket.OpenIssueCount, totalOpenIssueCount),
                OpenStoryPointShareRate: TodoDeadlineConventions.ComputeCompletionRate(unassignedBucket.OpenStoryPoints, totalOpenStoryPoints))
            : new UnassignedWorkloadDto(0, 0, 0, 0, 0, 0, 0, 0.0, 0.0);

        return new ProjectWorkloadSummaryDto(
            ProjectId: projectId,
            SprintId: sprintScope?.Id,
            SprintName: sprintScope?.Name,
            AssigneeFilter: assigneeFilter,
            TotalOpenIssueCount: totalOpenIssueCount,
            TotalOpenStoryPoints: totalOpenStoryPoints,
            TotalEstimatedOpenIssueCount: totalEstimatedOpenIssueCount,
            TotalUnestimatedOpenIssueCount: totalUnestimatedOpenIssueCount,
            Members: memberDtos,
            Unassigned: unassignedDto);
    }

    private sealed record MemberRow(
        string UserId,
        string DisplayName,
        string Email,
        ProjectRole Role);

    private sealed record IssueRow(
        int Id,
        IssueType Type,
        IssueStatus Status,
        string? AssigneeUserId,
        int? StoryPoints,
        int? SprintId,
        bool IsArchived,
        DateTime? ArchivedAtUtc);

    private sealed record HistoryRow(
        int Id,
        int IssueId,
        string Action,
        string? FieldName,
        string? OldValue,
        string? NewValue,
        DateTime OccurredAtUtc);

    private sealed record SprintIssueMetric(
        IssueStatus Status,
        int? StoryPoints);

    private sealed class WorkloadAccumulator
    {
        public int ToDoCount { get; private set; }
        public int InProgressCount { get; private set; }
        public int DoneIssueCount { get; private set; }
        public int OpenStoryPoints { get; private set; }
        public int EstimatedOpenIssueCount { get; private set; }
        public int UnestimatedOpenIssueCount { get; private set; }

        public int OpenIssueCount => ToDoCount + InProgressCount;

        public void Add(IssueStatus status, int? storyPoints)
        {
            if (status == IssueStatus.Done)
            {
                DoneIssueCount++;
                return;
            }

            if (status == IssueStatus.ToDo)
            {
                ToDoCount++;
            }
            else if (status == IssueStatus.InProgress)
            {
                InProgressCount++;
            }

            if (storyPoints.HasValue)
            {
                EstimatedOpenIssueCount++;
                OpenStoryPoints += Math.Max(0, storyPoints.Value);
            }
            else
            {
                UnestimatedOpenIssueCount++;
            }
        }
    }
}
