using TodoApp.Api.Contracts;

namespace TodoApp.Api.Entities;

/// <summary>
/// Represents a persisted todo item stored in SQLite.
/// </summary>
public class Todo
{
    public int Id { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public bool IsCompleted { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? Deadline { get; set; }

    public ICollection<Subtask> Subtasks { get; set; } = new List<Subtask>();

    public TodoPriority Priority { get; set; } = TodoPriority.Medium;

    public TodoStatus Status { get; set; } = TodoStatus.Todo;

    public int? CategoryId { get; set; }

    public Category? Category { get; set; }

    public string UserId { get; set; } = string.Empty;

    public ApplicationUser User { get; set; } = null!;

    public ICollection<TodoTag> TodoTags { get; set; } = new List<TodoTag>();
}
