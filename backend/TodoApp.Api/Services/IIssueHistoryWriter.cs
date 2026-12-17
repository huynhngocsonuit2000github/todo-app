using TodoApp.Api.Entities;

namespace TodoApp.Api.Services;

/// <summary>
/// Reusable audit writer for recording <see cref="IssueHistory"/> entries across issue, sprint, and board mutations.
/// </summary>
public interface IIssueHistoryWriter
{
    void RecordCreated(Issue issue, string actorUserId, DateTime occurredAtUtc);

    void RecordFieldChange(
        Issue issue,
        string actorUserId,
        string action,
        string fieldName,
        string? oldValue,
        string? newValue,
        DateTime occurredAtUtc);

    void RecordAction(
        Issue issue,
        string actorUserId,
        string action,
        DateTime occurredAtUtc);
}
