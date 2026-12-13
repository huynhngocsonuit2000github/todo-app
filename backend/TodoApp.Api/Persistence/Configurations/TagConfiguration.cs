using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TodoApp.Api.Entities;

namespace TodoApp.Api.Persistence.Configurations;

/// <summary>
/// Entity Framework Core relational configuration for <see cref="Tag"/>.
/// </summary>
public sealed class TagConfiguration : IEntityTypeConfiguration<Tag>
{
    public const int NameMaxLength = 100;
    public const int ColorMaxLength = 20;

    public void Configure(EntityTypeBuilder<Tag> builder)
    {
        builder.ToTable("Tags");

        builder.HasKey(tag => tag.Id);

        builder.Property(tag => tag.Id)
            .ValueGeneratedOnAdd();

        builder.Property(tag => tag.Name)
            .IsRequired()
            .HasMaxLength(NameMaxLength);

        builder.Property(tag => tag.Color)
            .IsRequired()
            .HasMaxLength(ColorMaxLength);

        builder.HasIndex(tag => tag.Name)
            .IsUnique();
    }
}
