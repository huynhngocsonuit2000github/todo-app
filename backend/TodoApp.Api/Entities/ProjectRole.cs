namespace TodoApp.Api.Entities;

/// <summary>
/// Role of a member within a specific project workspace.
/// </summary>
public enum ProjectRole
{
    Owner = 0,
    Admin = 1,
    Member = 2,
    Viewer = 3
}
