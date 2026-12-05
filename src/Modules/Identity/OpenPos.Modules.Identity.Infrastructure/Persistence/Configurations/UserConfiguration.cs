// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="User" /> to the table <c>identity.users</c>.</summary>
internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users");
        builder.HasKey(user => user.Id);
        builder.Ignore(user => user.DomainEvents);
        builder.Ignore(user => user.IsDisabled);
        builder.Ignore(user => user.IsActive);
        builder.Property(user => user.Username).IsRequired().HasMaxLength(110);
        builder.Property(user => user.FullName).IsRequired().HasMaxLength(200);
        builder.Property(user => user.Email).HasMaxLength(254);
        builder.Property(user => user.AvatarUrl).HasMaxLength(500);
        builder.Property(user => user.PasswordHash).IsRequired().HasMaxLength(300);
        builder.Property(user => user.PinHash).HasMaxLength(300);
        builder.Property(user => user.Status).HasUpperSnakeConversion(20);
        builder.Property(user => user.PermVersion).HasDefaultValue(1);
        builder.HasIndex(user => user.Username).IsUnique();
        builder.HasIndex(user => user.Email).IsUnique().HasFilter("email IS NOT NULL");
        builder.HasMany(user => user.Roles).WithOne().HasForeignKey(role => role.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(user => user.Roles).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
