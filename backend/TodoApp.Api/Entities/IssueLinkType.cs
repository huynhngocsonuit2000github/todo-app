namespace TodoApp.Api.Entities;

/// <summary>
/// Supported relationship types between two issues in the same project.
/// </summary>
public enum IssueLinkType
{
    Blocks = 0,
    IsBlockedBy = 1,
    RelatesTo = 2
}
