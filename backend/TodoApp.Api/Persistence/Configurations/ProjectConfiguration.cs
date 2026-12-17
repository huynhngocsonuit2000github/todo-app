using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TodoApp.Api.Entities;

namespace TodoApp.Api.Persistence.Configurations;

/// <summary>
/// Entity Framework Core relational configuration for <see cref="Project"/>.
/// </summary>
public sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public const int NameMaxLength = 120;
    public const int KeyMaxLength = 16;
    public const int DescriptionMaxLength = 2000;

    public void Configure(EntityTypeBuilder<Project> builder)
    {
        builder.ToTable("Projects");

        builder.HasKey(project => project.Id);

        builder.Property(project => project.Id)
            .ValueGeneratedOnAdd();

        builder.Property(project => project.Name)
            .IsRequired()
            .HasMaxLength(NameMaxLength);

        builder.Property(project => project.Key)
            .IsRequired()
            .HasMaxLength(KeyMaxLength);

        builder.Property(project => project.NormalizedKey)
            .IsRequired()
            .HasMaxLength(KeyMaxLength);

        builder.Property(project => project.Description)
            .HasMaxLength(DescriptionMaxLength);

        builder.Property(project => project.Status)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(20)
            .HasDefaultValue(ProjectStatus.Active);

        builder.Property(project => project.CreatedByUserId)
            .IsRequired();

        builder.Property(project => project.CreatedAtUtc)
            .IsRequired();

        builder.Property(project => project.UpdatedAtUtc)
            .IsRequired();

        builder.Property(project => project.NextIssueNumber)
            .IsRequired()
            .HasDefaultValue(1);

        builder.HasOne(project => project.CreatedByUser)
            .WithMany()
            .HasForeignKey(project => project.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(project => project.NormalizedKey)
            .IsUnique();

        builder.HasIndex(project => project.Status);
    }
}
