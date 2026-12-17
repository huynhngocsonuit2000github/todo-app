using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;

namespace TodoApp.Api.Services;

/// <summary>
/// Default EF Core implementation of <see cref="IIssueHistoryWriter"/>.
/// </summary>
public sealed class IssueHistoryWriter : IIssueHistoryWriter
{
    private readonly TodoDbContext _dbContext;

    public IssueHistoryWriter(TodoDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public void RecordCreated(Issue issue, string actorUserId, DateTime occurredAtUtc)
    {
        _dbContext.IssueHistory.Add(new IssueHistory
        {
            Issue = issue,
            ProjectId = issue.ProjectId,
            ActorUserId = actorUserId,
            Action = "Created",
            FieldName = null,
            OldValue = null,
            NewValue = issue.Key,
            OccurredAtUtc = occurredAtUtc
        });
    }

    public void RecordFieldChange(
        Issue issue,
        string actorUserId,
        string action,
        string fieldName,
        string? oldValue,
        string? newValue,
        DateTime occurredAtUtc)
    {
        _dbContext.IssueHistory.Add(new IssueHistory
        {
            IssueId = issue.Id,
            ProjectId = issue.ProjectId,
            ActorUserId = actorUserId,
            Action = action,
            FieldName = fieldName,
            OldValue = oldValue,
            NewValue = newValue,
            OccurredAtUtc = occurredAtUtc
        });
    }

    public void RecordAction(
        Issue issue,
        string actorUserId,
        string action,
        DateTime occurredAtUtc)
    {
        _dbContext.IssueHistory.Add(new IssueHistory
        {
            IssueId = issue.Id,
            ProjectId = issue.ProjectId,
            ActorUserId = actorUserId,
            Action = action,
            FieldName = null,
            OldValue = null,
            NewValue = null,
            OccurredAtUtc = occurredAtUtc
        });
    }
}
