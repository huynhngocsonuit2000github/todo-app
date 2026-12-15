namespace TodoApp.Api.Entities;

/// <summary>
/// Represents a tag that can be assigned to multiple todos.
/// </summary>
public class Tag
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Color { get; set; } = "#10b981";

    public string UserId { get; set; } = string.Empty;

    public ApplicationUser User { get; set; } = null!;

    public ICollection<TodoTag> TodoTags { get; set; } = new List<TodoTag>();
}
