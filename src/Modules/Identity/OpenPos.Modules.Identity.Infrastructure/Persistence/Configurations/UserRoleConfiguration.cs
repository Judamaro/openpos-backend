// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="UserRole" /> to the table <c>identity.user_roles</c>.</summary>
internal sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<UserRole> builder)
    {
        builder.ToTable("user_roles");
        builder.HasKey(userRole => userRole.Id);

        // Assignments are added to a tracked user (not with Add): without this EF would treat the client-assigned key as an existing row.
        builder.Property(userRole => userRole.Id).ValueGeneratedNever();
        builder.HasIndex(userRole => new { userRole.UserId, userRole.RoleId, userRole.BranchId }).IsUnique().AreNullsDistinct(false);
        builder.HasIndex(userRole => userRole.RoleId);
        builder.HasOne<Role>().WithMany().HasForeignKey(userRole => userRole.RoleId).OnDelete(DeleteBehavior.Cascade);
    }
}
