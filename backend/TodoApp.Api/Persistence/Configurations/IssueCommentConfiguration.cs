using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TodoApp.Api.Entities;

namespace TodoApp.Api.Persistence.Configurations;

public sealed class IssueCommentConfiguration : IEntityTypeConfiguration<IssueComment>
{
    public const int BodyMaxLength = 4000;

    public void Configure(EntityTypeBuilder<IssueComment> builder)
    {
        builder.ToTable("IssueComments");

        builder.HasKey(c => c.Id);

        builder.Property(c => c.AuthorUserId)
            .IsRequired();

        builder.Property(c => c.Body)
            .IsRequired()
            .HasMaxLength(BodyMaxLength);

        builder.Property(c => c.MentionedUserIdsJson)
            .HasMaxLength(4000);

        builder.Property(c => c.IsEdited)
            .IsRequired();

        builder.Property(c => c.Version)
            .IsRequired()
            .IsConcurrencyToken();

        builder.Property(c => c.CreatedAtUtc)
            .IsRequired();

        builder.HasIndex(c => new { c.ProjectId, c.IssueId, c.CreatedAtUtc });
        builder.HasIndex(c => c.AuthorUserId);

        builder.HasOne(c => c.Issue)
            .WithMany(i => i.Comments)
            .HasForeignKey(c => c.IssueId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(c => c.Project)
            .WithMany()
            .HasForeignKey(c => c.ProjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(c => c.AuthorUser)
            .WithMany()
            .HasForeignKey(c => c.AuthorUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
