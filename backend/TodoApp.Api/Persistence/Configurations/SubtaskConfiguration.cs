using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TodoApp.Api.Entities;

namespace TodoApp.Api.Persistence.Configurations;

/// <summary>
/// Entity Framework Core relational configuration for <see cref="Subtask"/>.
/// </summary>
public sealed class SubtaskConfiguration : IEntityTypeConfiguration<Subtask>
{
    public void Configure(EntityTypeBuilder<Subtask> builder)
    {
        builder.ToTable("Subtasks");

        builder.HasKey(subtask => subtask.Id);

        builder.Property(subtask => subtask.Id)
            .ValueGeneratedOnAdd();

        builder.Property(subtask => subtask.TodoId)
            .IsRequired();

        builder.Property(subtask => subtask.Title)
            .IsRequired()
            .HasMaxLength(TodoConfiguration.TitleMaxLength);

        builder.Property(subtask => subtask.IsCompleted)
            .IsRequired();

        builder.HasOne(subtask => subtask.Todo)
            .WithMany(todo => todo.Subtasks)
            .HasForeignKey(subtask => subtask.TodoId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(subtask => subtask.TodoId);
    }
}
