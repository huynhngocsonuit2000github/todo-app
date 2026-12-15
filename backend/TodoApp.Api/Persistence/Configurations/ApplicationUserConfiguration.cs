using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;

namespace TodoApp.Api.Persistence.Configurations;

/// <summary>
/// Entity Framework Core relational configuration for <see cref="ApplicationUser"/>.
/// </summary>
public sealed class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        builder.Property(user => user.DisplayName)
            .IsRequired()
            .HasMaxLength(TodoContractConstants.DisplayNameMaxLength);

        builder.Property(user => user.CreatedAtUtc)
            .IsRequired();
    }
}
