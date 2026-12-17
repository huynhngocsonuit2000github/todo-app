using System.ComponentModel.DataAnnotations;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence.Configurations;

namespace TodoApp.Api.Contracts;

/// <summary>
/// Issue summary and detail response contract.
/// </summary>
public sealed record IssueDto(
    int Id,
    int ProjectId,
    int IssueNumber,
    string Key,
    IssueType Type,
    string Title,
    string? Description,
    IssueStatus Status,
    IssuePriority Priority,
    string ReporterUserId,
    string ReporterDisplayName,
    string? AssigneeUserId,
    string? AssigneeDisplayName,
    int? ParentIssueId,
    string? ParentIssueKey,
    DateTime? DeadlineUtc,
    int? StoryPoints,
    bool IsArchived,
    DateTime? ArchivedAtUtc,
    int Version,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    int? SprintId = null,
    int BacklogOrder = 0);

/// <summary>
/// Issue history audit entry response contract.
/// </summary>
public sealed record IssueHistoryDto(
    int Id,
    int IssueId,
    string ActorUserId,
    string ActorDisplayName,
    string Action,
    string? FieldName,
    string? OldValue,
    string? NewValue,
    DateTime OccurredAtUtc);

/// <summary>
/// Request payload to create a new project issue.
/// </summary>
public sealed record CreateIssueRequest
{
    [Required]
    public IssueType Type { get; init; } = IssueType.Task;

    [Required]
    [StringLength(IssueConfiguration.TitleMaxLength, MinimumLength = 1)]
    public string Title { get; init; } = string.Empty;

    [StringLength(IssueConfiguration.DescriptionMaxLength)]
    public string? Description { get; init; }

    public IssueStatus Status { get; init; } = IssueStatus.ToDo;

    public IssuePriority Priority { get; init; } = IssuePriority.Medium;

    public string? AssigneeUserId { get; init; }

    public int? ParentIssueId { get; init; }

    public DateTime? DeadlineUtc { get; init; }

    [Range(0, 100)]
    public int? StoryPoints { get; init; }
}

/// <summary>
/// Request payload to update an existing project issue.
/// </summary>
public sealed record UpdateIssueRequest
{
    [Required]
    public IssueType Type { get; init; } = IssueType.Task;

    [Required]
    [StringLength(IssueConfiguration.TitleMaxLength, MinimumLength = 1)]
    public string Title { get; init; } = string.Empty;

    [StringLength(IssueConfiguration.DescriptionMaxLength)]
    public string? Description { get; init; }

    public IssueStatus Status { get; init; } = IssueStatus.ToDo;

    public IssuePriority Priority { get; init; } = IssuePriority.Medium;

    public string? AssigneeUserId { get; init; }

    public int? ParentIssueId { get; init; }

    public DateTime? DeadlineUtc { get; init; }

    [Range(0, 100)]
    public int? StoryPoints { get; init; }

    public int? Version { get; init; }
}

/// <summary>
/// Issue link response contract from the perspective of the queried issue.
/// </summary>
public sealed record IssueLinkDto(
    int Id,
    int ProjectId,
    int SourceIssueId,
    int TargetIssueId,
    IssueLinkType RelationType,
    int LinkedIssueId,
    string LinkedIssueKey,
    string LinkedIssueTitle,
    IssueStatus LinkedIssueStatus,
    IssueType LinkedIssueType,
    bool IsUnfinishedBlocker,
    DateTime CreatedAtUtc);

/// <summary>
/// Request payload to create a link from the current issue to another issue in the same project.
/// </summary>
public sealed record CreateIssueLinkRequest
{
    [Required]
    public int TargetIssueId { get; init; }

    [Required]
    public IssueLinkType LinkType { get; init; }
}

/// <summary>
/// Request payload to update only the workflow status of an issue (e.g. from Kanban board).
/// </summary>
public sealed record UpdateIssueStatusRequest
{
    [Required]
    public IssueStatus Status { get; init; }

    public int? Version { get; init; }
}

/// <summary>
/// Scoped project or sprint Kanban board response with issues grouped by status column.
/// </summary>
public sealed record ProjectBoardDto(
    int ProjectId,
    int? SprintId,
    string? SprintName,
    SprintStatus? SprintStatus,
    IReadOnlyList<IssueDto> ToDo,
    IReadOnlyList<IssueDto> InProgress,
    IReadOnlyList<IssueDto> Done);

/// <summary>
/// Mentioned project member summary in an issue comment.
/// </summary>
public sealed record IssueCommentMentionDto(
    string UserId,
    string DisplayName,
    string Email);

/// <summary>
/// Issue comment response contract.
/// </summary>
public sealed record IssueCommentDto(
    int Id,
    int IssueId,
    int ProjectId,
    string AuthorUserId,
    string AuthorDisplayName,
    string Body,
    IReadOnlyList<IssueCommentMentionDto> Mentions,
    bool IsEdited,
    int Version,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);

/// <summary>
/// Request payload to create a new comment on a project issue.
/// </summary>
public sealed record CreateIssueCommentRequest
{
    [Required]
    [StringLength(IssueCommentConfiguration.BodyMaxLength, MinimumLength = 1)]
    public string Body { get; init; } = string.Empty;

    public IReadOnlyList<string>? MentionedUserIds { get; init; }
}

/// <summary>
/// Request payload to update an existing comment on a project issue.
/// </summary>
public sealed record UpdateIssueCommentRequest
{
    [Required]
    [StringLength(IssueCommentConfiguration.BodyMaxLength, MinimumLength = 1)]
    public string Body { get; init; } = string.Empty;

    public IReadOnlyList<string>? MentionedUserIds { get; init; }

    public int? Version { get; init; }
}
