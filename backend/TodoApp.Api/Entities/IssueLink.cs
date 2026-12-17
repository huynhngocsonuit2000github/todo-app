namespace TodoApp.Api.Entities;

/// <summary>
/// Normalized directional or symmetric link between two issues within the same project.
/// </summary>
public class IssueLink
{
    public int Id { get; set; }

    public int ProjectId { get; set; }

    public Project Project { get; set; } = null!;

    public int SourceIssueId { get; set; }

    public Issue SourceIssue { get; set; } = null!;

    public int TargetIssueId { get; set; }

    public Issue TargetIssue { get; set; } = null!;

    public IssueLinkType LinkType { get; set; }

    public string CreatedByUserId { get; set; } = string.Empty;

    public ApplicationUser CreatedByUser { get; set; } = null!;

    public DateTime CreatedAtUtc { get; set; }
}
