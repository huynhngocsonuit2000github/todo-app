namespace TodoApp.Api.Entities;

/// <summary>
/// Project-scoped discussion comment on an <see cref="Entities.Issue"/>.
/// </summary>
public class IssueComment
{
    public int Id { get; set; }

    public int IssueId { get; set; }

    public Issue Issue { get; set; } = null!;

    public int ProjectId { get; set; }

    public Project Project { get; set; } = null!;

    public string AuthorUserId { get; set; } = string.Empty;

    public ApplicationUser AuthorUser { get; set; } = null!;

    public string Body { get; set; } = string.Empty;

    public string? MentionedUserIdsJson { get; set; }

    public bool IsEdited { get; set; }

    public int Version { get; set; } = 1;

    public DateTime CreatedAtUtc { get; set; }

    public DateTime? UpdatedAtUtc { get; set; }
}
