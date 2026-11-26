// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Identity.Domain;

namespace OpenPos.Modules.Identity.Infrastructure.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.ToTable("users");
        b.HasKey(x => x.Id);
        b.Ignore(x => x.DomainEvents);
        b.Ignore(x => x.IsDisabled);
        b.Ignore(x => x.IsActive);
        b.Property(x => x.Username).IsRequired().HasMaxLength(64);
        b.Property(x => x.FullName).IsRequired().HasMaxLength(200);
        b.Property(x => x.Email).HasMaxLength(254);
        b.Property(x => x.AvatarUrl).HasMaxLength(500);
        b.Property(x => x.PasswordHash).IsRequired().HasMaxLength(300);
        b.Property(x => x.PinHash).HasMaxLength(300);
        b.Property(x => x.Status).HasUpperSnakeConversion(20);
        b.Property(x => x.PermVersion).HasDefaultValue(1);
        b.HasIndex(x => x.Username).IsUnique();
        b.HasIndex(x => x.Email).IsUnique().HasFilter("email IS NOT NULL");
        b.HasMany(x => x.Roles).WithOne().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Roles).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> b)
    {
        b.ToTable("user_roles");
        b.HasKey(x => x.Id);

        // Assignments are added to a tracked user (not with Add): without this EF would treat the client-assigned key as an existing row.
        b.Property(x => x.Id).ValueGeneratedNever();
        b.HasIndex(x => new { x.UserId, x.RoleId, x.BranchId }).IsUnique().AreNullsDistinct(false);
        b.HasIndex(x => x.RoleId);
        b.HasOne<Role>().WithMany().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> b)
    {
        b.ToTable("roles");
        b.HasKey(x => x.Id);
        b.Ignore(x => x.DomainEvents);
        b.Ignore(x => x.IsImmutable);
        b.Ignore(x => x.PermissionCodes);
        b.Property(x => x.Code).IsRequired().HasMaxLength(40);
        b.Property(x => x.Name).IsRequired().HasMaxLength(100);
        b.Property(x => x.Limits)
            .HasColumnType("jsonb")
            .HasConversion(
                v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                s => JsonSerializer.Deserialize<RoleLimitValues>(s, (JsonSerializerOptions?)null) ?? RoleLimitValues.Unlimited);
        b.HasIndex(x => x.Code).IsUnique();
        b.HasMany(x => x.Permissions).WithOne().HasForeignKey(p => p.RoleId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Permissions).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class PermissionConfiguration : IEntityTypeConfiguration<Permission>
{
    public void Configure(EntityTypeBuilder<Permission> b)
    {
        b.ToTable("permissions");
        b.HasKey(x => x.Code);
        b.Property(x => x.Code).HasMaxLength(100);
        b.Property(x => x.Module).IsRequired().HasMaxLength(50);
        b.Property(x => x.Description).IsRequired().HasMaxLength(300);
    }
}

internal sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    public void Configure(EntityTypeBuilder<RolePermission> b)
    {
        b.ToTable("role_permissions");
        b.HasKey(x => new { x.RoleId, x.PermissionCode });
        b.Property(x => x.PermissionCode).HasMaxLength(100);
        b.HasOne<Permission>().WithMany().HasForeignKey(x => x.PermissionCode).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AuthSessionConfiguration : IEntityTypeConfiguration<AuthSession>
{
    public void Configure(EntityTypeBuilder<AuthSession> b)
    {
        b.ToTable("auth_sessions");
        b.HasKey(x => x.Id);
        b.Property(x => x.RefreshHash).IsRequired().HasMaxLength(64);
        b.Property(x => x.Ip).HasMaxLength(64);
        b.Property(x => x.UserAgent).HasMaxLength(300);
        b.HasIndex(x => x.RefreshHash).IsUnique();
        b.HasIndex(x => x.FamilyId);
        b.HasIndex(x => x.UserId);
        b.HasIndex(x => x.TerminalId).HasFilter("terminal_id IS NOT NULL");
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class LoginAttemptConfiguration : IEntityTypeConfiguration<LoginAttempt>
{
    public void Configure(EntityTypeBuilder<LoginAttempt> b)
    {
        b.ToTable("login_attempts");
        b.HasKey(x => x.Id);
        b.Property(x => x.Username).IsRequired().HasMaxLength(64);
        b.Property(x => x.Ip).IsRequired().HasMaxLength(64);
        b.HasIndex(x => new { x.UserId, x.AttemptedAt });
        b.HasIndex(x => new { x.Ip, x.AttemptedAt });
    }
}

internal sealed class PinAttemptConfiguration : IEntityTypeConfiguration<PinAttempt>
{
    public void Configure(EntityTypeBuilder<PinAttempt> b)
    {
        b.ToTable("pin_attempts");
        b.HasKey(x => x.Id);
        b.Property(x => x.ScopeKey).IsRequired().HasMaxLength(80);
        b.HasIndex(x => new { x.ScopeKey, x.AttemptedAt });
    }
}

internal sealed class OverrideTokenConfiguration : IEntityTypeConfiguration<OverrideToken>
{
    public void Configure(EntityTypeBuilder<OverrideToken> b)
    {
        b.ToTable("override_tokens");
        b.HasKey(x => x.Id);
        b.Property(x => x.TokenHash).IsRequired().HasMaxLength(64);
        b.Property(x => x.Permission).IsRequired().HasMaxLength(100);
        b.Property(x => x.Context).HasColumnType("jsonb");
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.HasIndex(x => x.ExpiresAt);
    }
}

internal sealed class ApiKeyConfiguration : IEntityTypeConfiguration<ApiKey>
{
    public void Configure(EntityTypeBuilder<ApiKey> b)
    {
        b.ToTable("api_keys");
        b.HasKey(x => x.Id);
        b.Ignore(x => x.DomainEvents);
        b.Ignore(x => x.IsRevoked);
        b.Property(x => x.Name).IsRequired().HasMaxLength(100);
        b.Property(x => x.KeyPrefix).IsRequired().HasMaxLength(20);
        b.Property(x => x.SecretHash).IsRequired().HasMaxLength(64);
        b.Property(x => x.Scopes)
            .HasColumnType("text[]")
            .HasConversion(
                v => v.ToArray(),
                a => a.ToList(),
                new ValueComparer<IReadOnlyList<string>>(
                    (x, y) => x!.SequenceEqual(y!),
                    x => x.Aggregate(0, (hash, item) => HashCode.Combine(hash, item)),
                    x => x.ToList()));
        b.HasIndex(x => x.UserId);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class SecuritySettingsConfiguration : IEntityTypeConfiguration<SecuritySettings>
{
    public void Configure(EntityTypeBuilder<SecuritySettings> b)
    {
        b.ToTable("security_settings");
        b.HasKey(x => x.Id);
        b.Ignore(x => x.DomainEvents);
        b.Ignore(x => x.LockoutWindow);
        b.Ignore(x => x.LockoutDuration);
    }
}
