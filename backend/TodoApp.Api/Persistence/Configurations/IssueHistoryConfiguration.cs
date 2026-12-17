using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TodoApp.Api.Entities;

namespace TodoApp.Api.Persistence.Configurations;

/// <summary>
/// Entity Framework Core relational configuration for <see cref="IssueHistory"/>.
/// </summary>
public sealed class IssueHistoryConfiguration : IEntityTypeConfiguration<IssueHistory>
{
    public const int ActionMaxLength = 40;
    public const int FieldNameMaxLength = 64;
    public const int ValueMaxLength = 500;

    public void Configure(EntityTypeBuilder<IssueHistory> builder)
    {
        builder.ToTable("IssueHistory");

        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.Id)
            .ValueGeneratedOnAdd();

        builder.Property(entry => entry.Action)
            .IsRequired()
            .HasMaxLength(ActionMaxLength);

        builder.Property(entry => entry.FieldName)
            .HasMaxLength(FieldNameMaxLength);

        builder.Property(entry => entry.OldValue)
            .HasMaxLength(ValueMaxLength);

        builder.Property(entry => entry.NewValue)
            .HasMaxLength(ValueMaxLength);

        builder.Property(entry => entry.ActorUserId)
            .IsRequired();

        builder.Property(entry => entry.OccurredAtUtc)
            .IsRequired();

        builder.HasOne(entry => entry.Issue)
            .WithMany(issue => issue.HistoryEntries)
            .HasForeignKey(entry => entry.IssueId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(entry => entry.Project)
            .WithMany()
            .HasForeignKey(entry => entry.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(entry => entry.ActorUser)
            .WithMany()
            .HasForeignKey(entry => entry.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(entry => new { entry.IssueId, entry.OccurredAtUtc });
        builder.HasIndex(entry => new { entry.ProjectId, entry.OccurredAtUtc });
    }
}
