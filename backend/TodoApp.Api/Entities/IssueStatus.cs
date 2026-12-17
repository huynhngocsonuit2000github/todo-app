namespace TodoApp.Api.Entities;

/// <summary>
/// Authoritative persisted workflow status for project issues.
/// </summary>
public enum IssueStatus
{
    ToDo = 0,
    InProgress = 1,
    Done = 2
}
