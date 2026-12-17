using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TodoApp.Api.Entities;

namespace TodoApp.Api.Persistence.Configurations;

/// <summary>
/// Entity Framework Core relational configuration for <see cref="IssueLink"/>.
/// </summary>
public sealed class IssueLinkConfiguration : IEntityTypeConfiguration<IssueLink>
{
    public void Configure(EntityTypeBuilder<IssueLink> builder)
    {
        builder.ToTable("IssueLinks");

        builder.HasKey(link => link.Id);

        builder.Property(link => link.Id)
            .ValueGeneratedOnAdd();

        builder.Property(link => link.ProjectId)
            .IsRequired();

        builder.Property(link => link.SourceIssueId)
            .IsRequired();

        builder.Property(link => link.TargetIssueId)
            .IsRequired();

        builder.Property(link => link.LinkType)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.Property(link => link.CreatedByUserId)
            .IsRequired();

        builder.Property(link => link.CreatedAtUtc)
            .IsRequired();

        builder.HasOne(link => link.Project)
            .WithMany()
            .HasForeignKey(link => link.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(link => link.SourceIssue)
            .WithMany()
            .HasForeignKey(link => link.SourceIssueId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(link => link.TargetIssue)
            .WithMany()
            .HasForeignKey(link => link.TargetIssueId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(link => link.CreatedByUser)
            .WithMany()
            .HasForeignKey(link => link.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(link => new { link.ProjectId, link.SourceIssueId, link.TargetIssueId, link.LinkType })
            .IsUnique();

        builder.HasIndex(link => new { link.ProjectId, link.TargetIssueId });
    }
}
