using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TodoApp.Api.Entities;

namespace TodoApp.Api.Persistence.Configurations;

/// <summary>
/// Entity Framework Core relational configuration for <see cref="TodoTag"/>.
/// </summary>
public sealed class TodoTagConfiguration : IEntityTypeConfiguration<TodoTag>
{
    public void Configure(EntityTypeBuilder<TodoTag> builder)
    {
        builder.ToTable("TodoTags");

        builder.HasKey(todoTag => new { todoTag.TodoId, todoTag.TagId });

        builder.HasOne(todoTag => todoTag.Todo)
            .WithMany(todo => todo.TodoTags)
            .HasForeignKey(todoTag => todoTag.TodoId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(todoTag => todoTag.Tag)
            .WithMany(tag => tag.TodoTags)
            .HasForeignKey(todoTag => todoTag.TagId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(todoTag => todoTag.TagId);
    }
}
