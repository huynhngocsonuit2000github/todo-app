using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TodoApp.Api.Entities;

namespace TodoApp.Api.Persistence.Configurations;

/// <summary>
/// Entity Framework Core mapping configuration for <see cref="Sprint"/>.
/// </summary>
public class SprintConfiguration : IEntityTypeConfiguration<Sprint>
{
    public const int NameMaxLength = 120;
    public const int GoalMaxLength = 1000;

    public void Configure(EntityTypeBuilder<Sprint> builder)
    {
        builder.ToTable("Sprints");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Name)
            .HasMaxLength(NameMaxLength)
            .IsRequired();

        builder.Property(x => x.Goal)
            .HasMaxLength(GoalMaxLength);

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(x => x.Version)
            .IsConcurrencyToken();

        builder.Property(x => x.CreatedAtUtc)
            .IsRequired();

        builder.Property(x => x.UpdatedAtUtc)
            .IsRequired();

        builder.HasOne(x => x.Project)
            .WithMany()
            .HasForeignKey(x => x.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.ProjectId, x.Status });

        builder.HasIndex(x => x.ProjectId)
            .HasFilter("\"Status\" = 'Active'")
            .IsUnique()
            .HasDatabaseName("IX_Sprints_ProjectId_Active");
    }
}
