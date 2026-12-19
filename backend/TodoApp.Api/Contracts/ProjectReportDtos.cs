using TodoApp.Api.Entities;

namespace TodoApp.Api.Contracts;

/// <summary>
/// Aggregate project-level issue counts, workflow status distribution, completion rate, and story-point metrics.
/// Excludes archived issues from active counts and progress while surfacing <see cref="ArchivedIssueCount"/> explicitly.
/// </summary>
public sealed record ProjectProgressMetricsDto(
    int TotalIssueCount,
    int ToDoCount,
    int InProgressCount,
    int DoneCount,
    int OpenIssueCount,
    int CompletedIssueCount,
    int ArchivedIssueCount,
    int BacklogIssueCount,
    int UnassignedIssueCount,
    double CompletionRate,
    int TotalStoryPoints,
    int CompletedStoryPoints,
    int RemainingStoryPoints,
    double StoryPointCompletionRate,
    int EstimatedIssueCount,
    int UnestimatedIssueCount,
    int EpicCount,
    int StoryCount,
    int TaskCount,
    int BugCount,
    int SubtaskCount);

/// <summary>
/// Sprint-level progress metrics by workflow status and story points.
/// Completed sprints preserve historical sprint scope (completed issues plus unfinished issues rolled over at completion).
/// </summary>
public sealed record SprintProgressReportDto(
    int SprintId,
    int ProjectId,
    string Name,
    string? Goal,
    SprintStatus Status,
    DateTime? StartDateUtc,
    DateTime? EndDateUtc,
    DateTime? StartedAtUtc,
    DateTime? CompletedAtUtc,
    bool IsHistoricalScope,
    int TotalIssueCount,
    int ToDoCount,
    int InProgressCount,
    int DoneCount,
    int OpenIssueCount,
    int CompletedIssueCount,
    int RolledOverIssueCount,
    double CompletionRate,
    int TotalStoryPoints,
    int CompletedStoryPoints,
    int RemainingStoryPoints,
    double StoryPointCompletionRate,
    int EstimatedIssueCount,
    int UnestimatedIssueCount);

/// <summary>
/// Active open workload summary for a single project member.
/// </summary>
public sealed record MemberWorkloadDto(
    string UserId,
    string DisplayName,
    string Email,
    ProjectRole Role,
    int OpenIssueCount,
    int ToDoCount,
    int InProgressCount,
    int DoneIssueCount,
    int OpenStoryPoints,
    int EstimatedOpenIssueCount,
    int UnestimatedOpenIssueCount,
    double OpenIssueShareRate,
    double OpenStoryPointShareRate);

/// <summary>
/// Explicit active open workload summary for unassigned issues.
/// </summary>
public sealed record UnassignedWorkloadDto(
    int OpenIssueCount,
    int ToDoCount,
    int InProgressCount,
    int DoneIssueCount,
    int OpenStoryPoints,
    int EstimatedOpenIssueCount,
    int UnestimatedOpenIssueCount,
    double OpenIssueShareRate,
    double OpenStoryPointShareRate);

/// <summary>
/// Scoped project or sprint workload breakdown across project members and unassigned issues.
/// Excludes archived issues from active workload.
/// </summary>
public sealed record ProjectWorkloadSummaryDto(
    int ProjectId,
    int? SprintId,
    string? SprintName,
    string? AssigneeFilter,
    int TotalOpenIssueCount,
    int TotalOpenStoryPoints,
    int TotalEstimatedOpenIssueCount,
    int TotalUnestimatedOpenIssueCount,
    IReadOnlyList<MemberWorkloadDto> Members,
    UnassignedWorkloadDto Unassigned);

/// <summary>
/// Complete project overview and reporting dashboard payload.
/// </summary>
public sealed record ProjectDashboardReportDto(
    int ProjectId,
    string ProjectKey,
    string ProjectName,
    ProjectStatus ProjectStatus,
    ProjectRole CurrentUserRole,
    int MemberCount,
    int? ActiveSprintId,
    int? SelectedSprintId,
    string? SelectedAssigneeUserId,
    ProjectProgressMetricsDto ProjectProgress,
    IReadOnlyList<SprintProgressReportDto> Sprints,
    SprintProgressReportDto? SelectedSprint,
    ProjectWorkloadSummaryDto Workload,
    DateTime ComputedAtUtc);
