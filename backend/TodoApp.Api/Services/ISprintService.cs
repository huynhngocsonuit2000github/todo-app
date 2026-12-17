using TodoApp.Api.Contracts;

namespace TodoApp.Api.Services;

/// <summary>
/// Manages project-scoped backlog ordering, sprint planning, and sprint lifecycle transitions.
/// </summary>
public interface ISprintService
{
    Task<ProjectOperationResult<BacklogResponseDto>> GetBacklogAsync(
        int projectId,
        string userId,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<IReadOnlyList<SprintDto>>> GetSprintsAsync(
        int projectId,
        string userId,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<SprintWithIssuesDto>> GetSprintByIdAsync(
        int projectId,
        int sprintId,
        string userId,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<SprintDto>> CreateSprintAsync(
        int projectId,
        string userId,
        CreateSprintRequest request,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<SprintDto>> UpdateSprintAsync(
        int projectId,
        int sprintId,
        string userId,
        UpdateSprintRequest request,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<SprintDto>> StartSprintAsync(
        int projectId,
        int sprintId,
        string userId,
        StartSprintRequest request,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<SprintDto>> CompleteSprintAsync(
        int projectId,
        int sprintId,
        string userId,
        CompleteSprintRequest request,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<IReadOnlyList<IssueDto>>> ReorderBacklogAsync(
        int projectId,
        string userId,
        ReorderIssuesRequest request,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<IReadOnlyList<IssueDto>>> ReorderSprintIssuesAsync(
        int projectId,
        int sprintId,
        string userId,
        ReorderIssuesRequest request,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<IssueDto>> MoveIssueToSprintAsync(
        int projectId,
        int issueId,
        string userId,
        MoveIssueToSprintRequest request,
        CancellationToken cancellationToken = default);
}
