using System.ComponentModel.DataAnnotations;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence.Configurations;

namespace TodoApp.Api.Contracts;

/// <summary>
/// Sprint summary and lifecycle response contract.
/// </summary>
public sealed record SprintDto(
    int Id,
    int ProjectId,
    string Name,
    string? Goal,
    SprintStatus Status,
    DateTime? StartDateUtc,
    DateTime? EndDateUtc,
    DateTime? StartedAtUtc,
    DateTime? CompletedAtUtc,
    int Version,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    int TotalIssueCount,
    int CompletedIssueCount);

/// <summary>
/// Sprint paired with its ordered issues.
/// </summary>
public sealed record SprintWithIssuesDto(
    SprintDto Sprint,
    IReadOnlyList<IssueDto> Issues);

/// <summary>
/// Combined project backlog and sprints planning view.
/// </summary>
public sealed record BacklogResponseDto(
    IReadOnlyList<IssueDto> BacklogIssues,
    IReadOnlyList<SprintWithIssuesDto> Sprints);

/// <summary>
/// Request payload to create a planned sprint.
/// </summary>
public sealed record CreateSprintRequest
{
    [Required]
    [StringLength(SprintConfiguration.NameMaxLength, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;

    [StringLength(SprintConfiguration.GoalMaxLength)]
    public string? Goal { get; init; }

    public DateTime? StartDateUtc { get; init; }

    public DateTime? EndDateUtc { get; init; }
}

/// <summary>
/// Request payload to update a planned or active sprint's metadata and dates.
/// </summary>
public sealed record UpdateSprintRequest
{
    [Required]
    [StringLength(SprintConfiguration.NameMaxLength, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;

    [StringLength(SprintConfiguration.GoalMaxLength)]
    public string? Goal { get; init; }

    public DateTime? StartDateUtc { get; init; }

    public DateTime? EndDateUtc { get; init; }
}

/// <summary>
/// Request payload to start a planned sprint.
/// </summary>
public sealed record StartSprintRequest
{
    public DateTime? StartDateUtc { get; init; }

    public DateTime? EndDateUtc { get; init; }
}

/// <summary>
/// Request payload to complete an active sprint and route unfinished issues.
/// </summary>
public sealed record CompleteSprintRequest
{
    /// <summary>
    /// Optional planned sprint ID in the same project to receive unfinished issues.
    /// When null, unfinished issues are moved to the project backlog.
    /// </summary>
    public int? TargetSprintId { get; init; }
}

/// <summary>
/// Request payload to persist issue ordering within the backlog or a sprint.
/// </summary>
public sealed record ReorderIssuesRequest
{
    [Required]
    public IReadOnlyList<int> OrderedIssueIds { get; init; } = Array.Empty<int>();
}

/// <summary>
/// Request payload to move an issue between the backlog and a sprint.
/// </summary>
public sealed record MoveIssueToSprintRequest
{
    /// <summary>
    /// Target sprint ID in the same project, or null to move the issue to the backlog.
    /// </summary>
    public int? SprintId { get; init; }

    public int? TargetOrder { get; init; }
}
