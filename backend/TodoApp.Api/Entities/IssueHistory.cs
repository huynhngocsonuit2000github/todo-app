namespace TodoApp.Api.Entities;

/// <summary>
/// Immutable audit trail entry for issue mutations.
/// </summary>
public class IssueHistory
{
    public int Id { get; set; }

    public int IssueId { get; set; }

    public Issue Issue { get; set; } = null!;

    public int ProjectId { get; set; }

    public Project Project { get; set; } = null!;

    public string ActorUserId { get; set; } = string.Empty;

    public ApplicationUser ActorUser { get; set; } = null!;

    public string Action { get; set; } = string.Empty;

    public string? FieldName { get; set; }

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }

    public DateTime OccurredAtUtc { get; set; }
}
