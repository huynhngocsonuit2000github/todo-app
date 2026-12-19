using TodoApp.Api.Contracts;

namespace TodoApp.Api.Services;

/// <summary>
/// Computes project-scoped overview, sprint progress, and member workload reports
/// from authoritative project Issue, Sprint, ProjectMember, and IssueHistory records.
/// </summary>
public interface IProjectReportService
{
    Task<ProjectOperationResult<ProjectDashboardReportDto>> GetDashboardAsync(
        int projectId,
        string userId,
        int? sprintId = null,
        string? assigneeUserId = null,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<SprintProgressReportDto>> GetSprintReportAsync(
        int projectId,
        int sprintId,
        string userId,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<ProjectWorkloadSummaryDto>> GetWorkloadAsync(
        int projectId,
        string userId,
        int? sprintId = null,
        string? assigneeUserId = null,
        CancellationToken cancellationToken = default);
}
