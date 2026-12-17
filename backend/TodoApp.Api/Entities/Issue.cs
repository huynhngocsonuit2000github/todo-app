namespace TodoApp.Api.Entities;

/// <summary>
/// Project-scoped issue entity, independent from personal <see cref="Todo"/> items.
/// </summary>
public class Issue
{
    public int Id { get; set; }

    public int ProjectId { get; set; }

    public Project Project { get; set; } = null!;

    public int IssueNumber { get; set; }

    public string Key { get; set; } = string.Empty;

    public string NormalizedKey { get; set; } = string.Empty;

    public IssueType Type { get; set; } = IssueType.Task;

    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    public IssueStatus Status { get; set; } = IssueStatus.ToDo;

    public IssuePriority Priority { get; set; } = IssuePriority.Medium;

    public string ReporterUserId { get; set; } = string.Empty;

    public ApplicationUser ReporterUser { get; set; } = null!;

    public string? AssigneeUserId { get; set; }

    public ApplicationUser? AssigneeUser { get; set; }

    public int? ParentIssueId { get; set; }

    public Issue? ParentIssue { get; set; }

    public ICollection<Issue> ChildIssues { get; set; } = new List<Issue>();

    public DateTime? DeadlineUtc { get; set; }

    public int? StoryPoints { get; set; }

    public int? SprintId { get; set; }

    public Sprint? Sprint { get; set; }

    public int BacklogOrder { get; set; }

    public bool IsArchived { get; set; }

    public DateTime? ArchivedAtUtc { get; set; }

    public int Version { get; set; } = 1;

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public ICollection<IssueHistory> HistoryEntries { get; set; } = new List<IssueHistory>();

    public ICollection<IssueComment> Comments { get; set; } = new List<IssueComment>();
}
