// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="Role" /> to the table <c>identity.roles</c>.</summary>
internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("roles");
        builder.HasKey(role => role.Id);
        builder.Ignore(role => role.DomainEvents);
        builder.Ignore(role => role.IsImmutable);
        builder.Ignore(role => role.IsPluginRole);
        builder.Ignore(role => role.PermissionCodes);
        builder.Property(role => role.Code).IsRequired().HasMaxLength(110);
        builder.Property(role => role.Name).IsRequired().HasMaxLength(100);
        builder.Property(role => role.Limits)
            .HasColumnType("jsonb")
            .HasConversion(
                limits => JsonSerializer.Serialize(limits, (JsonSerializerOptions?)null),
                json => JsonSerializer.Deserialize<RoleLimitValues>(json, (JsonSerializerOptions?)null) ?? RoleLimitValues.Unlimited);
        builder.HasIndex(role => role.Code).IsUnique();
        builder.HasMany(role => role.Permissions).WithOne().HasForeignKey(permission => permission.RoleId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(role => role.Permissions).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
