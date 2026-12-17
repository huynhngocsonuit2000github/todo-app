using System.ComponentModel.DataAnnotations;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence.Configurations;

namespace TodoApp.Api.Contracts;

/// <summary>
/// Project workspace summary and detail response contract.
/// </summary>
public sealed record ProjectDto(
    int Id,
    string Name,
    string Key,
    string? Description,
    ProjectStatus Status,
    ProjectRole CurrentUserRole,
    int MemberCount,
    string CreatedByUserId,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    DateTime? ArchivedAtUtc);

/// <summary>
/// Request payload to create a new private project workspace.
/// </summary>
public sealed record CreateProjectRequest
{
    [Required]
    [StringLength(ProjectConfiguration.NameMaxLength, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;

    [Required]
    [StringLength(ProjectConfiguration.KeyMaxLength, MinimumLength = 2)]
    [RegularExpression("^[A-Za-z][A-Za-z0-9]{1,15}$", ErrorMessage = "Project key must start with a letter and contain 2 to 16 alphanumeric characters.")]
    public string Key { get; init; } = string.Empty;

    [StringLength(ProjectConfiguration.DescriptionMaxLength)]
    public string? Description { get; init; }
}

/// <summary>
/// Request payload to update project name and description. Project key is immutable.
/// </summary>
public sealed record UpdateProjectRequest
{
    [Required]
    [StringLength(ProjectConfiguration.NameMaxLength, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;

    [StringLength(ProjectConfiguration.DescriptionMaxLength)]
    public string? Description { get; init; }
}

/// <summary>
/// Project member response contract.
/// </summary>
public sealed record ProjectMemberDto(
    int Id,
    int ProjectId,
    string UserId,
    string Email,
    string DisplayName,
    ProjectRole Role,
    DateTime JoinedAtUtc,
    DateTime UpdatedAtUtc);

/// <summary>
/// Request payload to add an existing account to a project.
/// </summary>
public sealed record AddProjectMemberRequest
{
    [Required]
    [EmailAddress]
    public string Email { get; init; } = string.Empty;

    public ProjectRole Role { get; init; } = ProjectRole.Member;
}

/// <summary>
/// Request payload to update a project member's role.
/// </summary>
public sealed record UpdateProjectMemberRoleRequest
{
    [Required]
    public ProjectRole Role { get; init; }
}
