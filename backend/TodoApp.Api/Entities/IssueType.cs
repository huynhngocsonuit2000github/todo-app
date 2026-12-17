namespace TodoApp.Api.Entities;

/// <summary>
/// Issue type within a project workspace.
/// </summary>
public enum IssueType
{
    Epic = 0,
    Story = 1,
    Task = 2,
    Bug = 3,
    Subtask = 4
}
