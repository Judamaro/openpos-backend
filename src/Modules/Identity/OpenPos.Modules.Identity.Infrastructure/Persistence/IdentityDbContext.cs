// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Identity.Domain;

namespace OpenPos.Modules.Identity.Infrastructure.Persistence;

/// <summary>DbContext of the <c>identity</c> schema: users, roles, permissions, sessions, attempts, override tokens, API keys, security settings.</summary>
public sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options, ModuleDbContextServices? services = null)
    : ModuleDbContext(options, services)
{
    public const string SchemaName = "identity";

    public DbSet<User> Users => Set<User>();

    public DbSet<UserRole> UserRoles => Set<UserRole>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<Permission> Permissions => Set<Permission>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    public DbSet<AuthSession> AuthSessions => Set<AuthSession>();

    public DbSet<LoginAttempt> LoginAttempts => Set<LoginAttempt>();

    public DbSet<PinAttempt> PinAttempts => Set<PinAttempt>();

    public DbSet<OverrideToken> OverrideTokens => Set<OverrideToken>();

    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();

    public DbSet<SecuritySettings> SecuritySettings => Set<SecuritySettings>();

    protected override string Schema => SchemaName;

    protected override void ConfigureModule(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(IdentityDbContext).Assembly);
}
