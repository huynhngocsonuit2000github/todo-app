namespace TodoApp.Api.Entities;

/// <summary>
/// Join entity representing the many-to-many relationship between <see cref="Todo"/> and <see cref="Tag"/>.
/// </summary>
public class TodoTag
{
    public int TodoId { get; set; }

    public Todo Todo { get; set; } = null!;

    public int TagId { get; set; }

    public Tag Tag { get; set; } = null!;
}
