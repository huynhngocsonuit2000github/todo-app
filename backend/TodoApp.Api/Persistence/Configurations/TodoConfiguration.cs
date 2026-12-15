using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TodoApp.Api.Entities;

namespace TodoApp.Api.Persistence.Configurations;

/// <summary>
/// Entity Framework Core relational configuration for <see cref="Todo"/>.
/// </summary>
public sealed class TodoConfiguration : IEntityTypeConfiguration<Todo>
{
    public const int TitleMaxLength = 200;
    public const int DescriptionMaxLength = 2000;

    public void Configure(EntityTypeBuilder<Todo> builder)
    {
        builder.ToTable("Todos");

        builder.HasKey(todo => todo.Id);

        builder.Property(todo => todo.Id)
            .ValueGeneratedOnAdd();

        builder.Property(todo => todo.Title)
            .IsRequired()
            .HasMaxLength(TitleMaxLength);

        builder.Property(todo => todo.Description)
            .IsRequired()
            .HasMaxLength(DescriptionMaxLength);

        builder.Property(todo => todo.IsCompleted)
            .IsRequired();

        builder.Property(todo => todo.CreatedAt)
            .IsRequired();

        builder.Property(todo => todo.Deadline)
            .IsRequired(false);

        builder.Property(todo => todo.Priority)
            .IsRequired();

        builder.Property(todo => todo.Status)
            .IsRequired();

        builder.Property(todo => todo.CategoryId)
            .IsRequired(false);

        builder.Property(todo => todo.UserId)
            .IsRequired();

        builder.HasOne(todo => todo.Category)
            .WithMany(category => category.Todos)
            .HasForeignKey(todo => todo.CategoryId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(todo => todo.User)
            .WithMany(user => user.Todos)
            .HasForeignKey(todo => todo.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(todo => todo.IsCompleted);
        builder.HasIndex(todo => todo.Deadline);
        builder.HasIndex(todo => todo.CreatedAt);
        builder.HasIndex(todo => todo.Priority);
        builder.HasIndex(todo => todo.Status);
        builder.HasIndex(todo => todo.CategoryId);
        builder.HasIndex(todo => todo.UserId);
    }
}
