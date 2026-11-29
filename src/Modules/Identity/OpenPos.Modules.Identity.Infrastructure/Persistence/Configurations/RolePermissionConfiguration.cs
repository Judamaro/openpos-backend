// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="RolePermission" /> to the table <c>identity.role_permissions</c>.</summary>
internal sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<RolePermission> builder)
    {
        builder.ToTable("role_permissions");
        builder.HasKey(rolePermission => new { rolePermission.RoleId, rolePermission.PermissionCode });
        builder.Property(rolePermission => rolePermission.PermissionCode).HasMaxLength(100);
        builder.HasOne<Permission>().WithMany().HasForeignKey(rolePermission => rolePermission.PermissionCode).OnDelete(DeleteBehavior.Restrict);
    }
}
