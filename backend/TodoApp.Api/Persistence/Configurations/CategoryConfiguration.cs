using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TodoApp.Api.Entities;

namespace TodoApp.Api.Persistence.Configurations;

/// <summary>
/// Entity Framework Core relational configuration for <see cref="Category"/>.
/// </summary>
public sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public const int NameMaxLength = 100;
    public const int ColorMaxLength = 20;

    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("Categories");

        builder.HasKey(category => category.Id);

        builder.Property(category => category.Id)
            .ValueGeneratedOnAdd();

        builder.Property(category => category.Name)
            .IsRequired()
            .HasMaxLength(NameMaxLength);

        builder.Property(category => category.Color)
            .IsRequired()
            .HasMaxLength(ColorMaxLength);

        builder.HasIndex(category => category.Name)
            .IsUnique();
    }
}
