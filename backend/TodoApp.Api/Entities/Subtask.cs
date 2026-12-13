namespace TodoApp.Api.Entities;

/// <summary>
/// Represents a persisted subtask item belonging to a parent <see cref="Todo"/>.
/// </summary>
public class Subtask
{
    public int Id { get; set; }

    public int TodoId { get; set; }

    public string Title { get; set; } = string.Empty;

    public bool IsCompleted { get; set; }

    public Todo? Todo { get; set; }
}
