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

        builder.Property(tag => tag.UserId)
            .IsRequired();

        builder.HasOne(tag => tag.User)
            .WithMany(user => user.Tags)
            .HasForeignKey(tag => tag.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(tag => tag.UserId);

        builder.HasIndex(tag => new { tag.UserId, tag.Name })
            .IsUnique();
    }
}
