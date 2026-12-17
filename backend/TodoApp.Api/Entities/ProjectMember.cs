namespace TodoApp.Api.Entities;

/// <summary>
/// Project-local membership linking an <see cref="ApplicationUser"/> to a <see cref="Project"/> with a <see cref="ProjectRole"/>.
/// </summary>
public class ProjectMember
{
    public int Id { get; set; }

    public int ProjectId { get; set; }

    public Project Project { get; set; } = null!;

    public string UserId { get; set; } = string.Empty;

    public ApplicationUser User { get; set; } = null!;

    public ProjectRole Role { get; set; } = ProjectRole.Member;

    public DateTime JoinedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }
}
