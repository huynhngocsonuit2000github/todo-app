using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;

namespace TodoApp.Api.Services;

/// <summary>
/// Query filter options for listing project issues.
/// </summary>
public sealed record IssueListFilter(
    string? Search = null,
    IssueType? Type = null,
    IssueStatus? Status = null,
    IssuePriority? Priority = null,
    string? AssigneeUserId = null,
    int? ParentIssueId = null,
    bool IncludeArchived = false);

/// <summary>
/// Project-scoped issue lifecycle, hierarchy, and assignment service.
/// </summary>
public interface IIssueService
{
    Task<ProjectOperationResult<IReadOnlyList<IssueDto>>> GetIssuesAsync(
        int projectId,
        string userId,
        IssueListFilter? filter = null,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<IssueDto>> GetIssueByIdAsync(
        int projectId,
        int issueId,
        string userId,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<IReadOnlyList<IssueHistoryDto>>> GetIssueHistoryAsync(
        int projectId,
        int issueId,
        string userId,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<IssueDto>> CreateIssueAsync(
        int projectId,
        string userId,
        CreateIssueRequest request,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<IssueDto>> UpdateIssueAsync(
        int projectId,
        int issueId,
        string userId,
        UpdateIssueRequest request,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<IssueDto>> ArchiveIssueAsync(
        int projectId,
        int issueId,
        string userId,
        int? expectedVersion = null,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<ProjectBoardDto>> GetBoardAsync(
        int projectId,
        string userId,
        int? sprintId = null,
        IssueListFilter? filter = null,
        CancellationToken cancellationToken = default);

    Task<ProjectOperationResult<IssueDto>> UpdateIssueStatusAsync(
        int projectId,
        int issueId,
        string userId,
        UpdateIssueStatusRequest request,
        CancellationToken cancellationToken = default);
}
