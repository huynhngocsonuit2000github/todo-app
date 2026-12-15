using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TodoApp.Api.Entities;

namespace TodoApp.Api.Persistence.Configurations;

/// <summary>
/// Entity Framework Core relational configuration for <see cref="RefreshToken"/>.
/// </summary>
public sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public const int FamilyIdMaxLength = 64;
    public const int TokenHashMaxLength = 128;
    public const int RevocationReasonMaxLength = 100;

    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("RefreshTokens");

        builder.HasKey(token => token.Id);

        builder.Property(token => token.Id)
            .ValueGeneratedOnAdd();

        builder.Property(token => token.UserId)
            .IsRequired();

        builder.Property(token => token.FamilyId)
            .IsRequired()
            .HasMaxLength(FamilyIdMaxLength);

        builder.Property(token => token.TokenHash)
            .IsRequired()
            .HasMaxLength(TokenHashMaxLength);

        builder.Property(token => token.CreatedAtUtc)
            .IsRequired();

        builder.Property(token => token.ExpiresAtUtc)
            .IsRequired();

        builder.Property(token => token.SessionExpiresAtUtc)
            .IsRequired();

        builder.Property(token => token.IsPersistent)
            .IsRequired();

        builder.Property(token => token.RevokedAtUtc)
            .IsRequired(false);

        builder.Property(token => token.ReplacedByTokenHash)
            .IsRequired(false)
            .HasMaxLength(TokenHashMaxLength);

        builder.Property(token => token.RevocationReason)
            .IsRequired(false)
            .HasMaxLength(RevocationReasonMaxLength);

        builder.HasOne(token => token.User)
            .WithMany(user => user.RefreshTokens)
            .HasForeignKey(token => token.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(token => token.TokenHash)
            .IsUnique();

        builder.HasIndex(token => token.UserId);
        builder.HasIndex(token => token.FamilyId);
        builder.HasIndex(token => token.ExpiresAtUtc);
    }
}
