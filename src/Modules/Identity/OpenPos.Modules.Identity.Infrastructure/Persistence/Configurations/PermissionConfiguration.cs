// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="Permission" /> to the table <c>identity.permissions</c>.</summary>
internal sealed class PermissionConfiguration : IEntityTypeConfiguration<Permission>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Permission> builder)
    {
        builder.ToTable("permissions");
        builder.HasKey(permission => permission.Code);
        builder.Property(permission => permission.Code).HasMaxLength(100);
        builder.Property(permission => permission.Module).IsRequired().HasMaxLength(50);
        builder.Property(permission => permission.Description).IsRequired().HasMaxLength(300);
    }
}
