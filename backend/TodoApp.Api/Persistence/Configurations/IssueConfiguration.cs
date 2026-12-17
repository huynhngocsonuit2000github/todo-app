using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TodoApp.Api.Entities;

namespace TodoApp.Api.Persistence.Configurations;

/// <summary>
/// Entity Framework Core relational configuration for <see cref="Issue"/>.
/// </summary>
public sealed class IssueConfiguration : IEntityTypeConfiguration<Issue>
{
    public const int KeyMaxLength = 32;
    public const int TitleMaxLength = 200;
    public const int DescriptionMaxLength = 4000;

    public void Configure(EntityTypeBuilder<Issue> builder)
    {
        builder.ToTable("Issues");

        builder.HasKey(issue => issue.Id);

        builder.Property(issue => issue.Id)
            .ValueGeneratedOnAdd();

        builder.Property(issue => issue.ProjectId)
            .IsRequired();

        builder.Property(issue => issue.IssueNumber)
            .IsRequired();

        builder.Property(issue => issue.Key)
            .IsRequired()
            .HasMaxLength(KeyMaxLength);

        builder.Property(issue => issue.NormalizedKey)
            .IsRequired()
            .HasMaxLength(KeyMaxLength);

        builder.Property(issue => issue.Type)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.Property(issue => issue.Title)
            .IsRequired()
            .HasMaxLength(TitleMaxLength);

        builder.Property(issue => issue.Description)
            .HasMaxLength(DescriptionMaxLength);

        builder.Property(issue => issue.Status)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(20)
            .HasDefaultValue(IssueStatus.ToDo);

        builder.Property(issue => issue.Priority)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(20)
            .HasDefaultValue(IssuePriority.Medium);

        builder.Property(issue => issue.ReporterUserId)
            .IsRequired();

        builder.Property(issue => issue.IsArchived)
            .IsRequired()
            .HasDefaultValue(false);

        builder.Property(issue => issue.Version)
            .IsRequired()
            .IsConcurrencyToken()
            .HasDefaultValue(1);

        builder.Property(issue => issue.CreatedAtUtc)
            .IsRequired();

        builder.Property(issue => issue.UpdatedAtUtc)
            .IsRequired();

        builder.HasOne(issue => issue.Project)
            .WithMany()
            .HasForeignKey(issue => issue.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(issue => issue.ReporterUser)
            .WithMany()
            .HasForeignKey(issue => issue.ReporterUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(issue => issue.AssigneeUser)
            .WithMany()
            .HasForeignKey(issue => issue.AssigneeUserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(issue => issue.ParentIssue)
            .WithMany(parent => parent.ChildIssues)
            .HasForeignKey(issue => issue.ParentIssueId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(issue => issue.Sprint)
            .WithMany(sprint => sprint.Issues)
            .HasForeignKey(issue => issue.SprintId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(issue => new { issue.ProjectId, issue.IssueNumber })
            .IsUnique();

        builder.HasIndex(issue => issue.NormalizedKey)
            .IsUnique();

        builder.HasIndex(issue => new { issue.ProjectId, issue.IsArchived, issue.Status });
        builder.HasIndex(issue => new { issue.ProjectId, issue.AssigneeUserId });
        builder.HasIndex(issue => new { issue.ProjectId, issue.SprintId, issue.BacklogOrder });
        builder.HasIndex(issue => issue.ParentIssueId);
    }
}
