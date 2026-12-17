namespace TodoApp.Api.Entities;

/// <summary>
/// Project-scoped sprint for time-boxed issue planning and execution.
/// </summary>
public class Sprint
{
    public int Id { get; set; }

    public int ProjectId { get; set; }

    public Project Project { get; set; } = null!;

    public string Name { get; set; } = string.Empty;

    public string? Goal { get; set; }

    public SprintStatus Status { get; set; } = SprintStatus.Planned;

    public DateTime? StartDateUtc { get; set; }

    public DateTime? EndDateUtc { get; set; }

    public DateTime? StartedAtUtc { get; set; }

    public DateTime? CompletedAtUtc { get; set; }

    public int Version { get; set; } = 1;

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public ICollection<Issue> Issues { get; set; } = new List<Issue>();
}
