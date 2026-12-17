using TodoApp.Api.Contracts;

namespace TodoApp.Api.Services;

/// <summary>
/// Manages issue relationships and dependency blockers within a project.
/// </summary>
public interface IIssueLinkService
{
    Task<ProjectOperationResult<IReadOnlyList<IssueLinkDto>>> GetIssueLinksAsync(
        int projectId,
        int issueId,
        string userId,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<IssueLinkDto>> CreateIssueLinkAsync(
        int projectId,
        int issueId,
        string userId,
        CreateIssueLinkRequest request,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<bool>> DeleteIssueLinkAsync(
        int projectId,
        int issueId,
        int linkId,
        string userId,
        CancellationToken cancellationToken = default);
}
