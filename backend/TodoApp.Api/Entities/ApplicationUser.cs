using Microsoft.AspNetCore.Identity;

namespace TodoApp.Api.Entities;

/// <summary>
/// ASP.NET Core Identity user entity for TodoApp accounts.
/// </summary>
public class ApplicationUser : IdentityUser
{
    public string DisplayName { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; }

    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();

    public ICollection<Todo> Todos { get; set; } = new List<Todo>();

    public ICollection<Category> Categories { get; set; } = new List<Category>();

    public ICollection<Tag> Tags { get; set; } = new List<Tag>();
}
