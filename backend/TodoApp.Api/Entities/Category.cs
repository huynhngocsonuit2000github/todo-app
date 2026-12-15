namespace TodoApp.Api.Entities;

/// <summary>
/// Represents a category that can be assigned to zero or more todos.
/// </summary>
public class Category
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Color { get; set; } = "#3b82f6";

    public string UserId { get; set; } = string.Empty;

    public ApplicationUser User { get; set; } = null!;

    public ICollection<Todo> Todos { get; set; } = new List<Todo>();
}
