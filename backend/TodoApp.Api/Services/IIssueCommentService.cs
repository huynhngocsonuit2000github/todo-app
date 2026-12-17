using TodoApp.Api.Contracts;

namespace TodoApp.Api.Services;

/// <summary>
/// Project-scoped issue comment and mention service.
/// </summary>
public interface IIssueCommentService
{
    Task<ProjectOperationResult<IReadOnlyList<IssueCommentDto>>> GetCommentsAsync(
        int projectId,
        int issueId,
        string userId,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<IssueCommentDto>> CreateCommentAsync(
        int projectId,
        int issueId,
        string userId,
        CreateIssueCommentRequest request,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<IssueCommentDto>> UpdateCommentAsync(
        int projectId,
        int issueId,
        int commentId,
        string userId,
        UpdateIssueCommentRequest request,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<bool>> DeleteCommentAsync(
        int projectId,
        int issueId,
        int commentId,
        string userId,
        CancellationToken cancellationToken = default);
}
