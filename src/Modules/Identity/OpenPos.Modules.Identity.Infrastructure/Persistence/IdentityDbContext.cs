// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Persistence;

/// <summary>DbContext of the <c>identity</c> schema: users, roles, permissions, sessions, attempts, override tokens, API keys, security settings.</summary>
/// <param name="options">The context options.</param>
/// <param name="services">The shared services of module contexts (audit stamps, tenancy), or null at design time.</param>
internal sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options, ModuleDbContextServices? services = null)
    : ModuleDbContext(options, services)
{
    /// <summary>Name of the database schema of the module.</summary>
    public const string SchemaName = "identity";

    /// <summary>Gets the users.</summary>
    public DbSet<User> Users => Set<User>();

    /// <summary>Gets the role assignments of the users.</summary>
    public DbSet<UserRole> UserRoles => Set<UserRole>();

    /// <summary>Gets the roles.</summary>
    public DbSet<Role> Roles => Set<Role>();

    /// <summary>Gets the permission catalog.</summary>
    public DbSet<Permission> Permissions => Set<Permission>();

    /// <summary>Gets the permissions granted to roles.</summary>
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    /// <summary>Gets the refresh tokens of the login sessions.</summary>
    public DbSet<AuthSession> AuthSessions => Set<AuthSession>();

    /// <summary>Gets the password login attempts.</summary>
    public DbSet<LoginAttempt> LoginAttempts => Set<LoginAttempt>();

    /// <summary>Gets the PIN attempts.</summary>
    public DbSet<PinAttempt> PinAttempts => Set<PinAttempt>();

    /// <summary>Gets the supervisor override tokens.</summary>
    public DbSet<OverrideToken> OverrideTokens => Set<OverrideToken>();

    /// <summary>Gets the API keys.</summary>
    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();

    /// <summary>Gets the password and lockout policy.</summary>
    public DbSet<SecuritySettings> SecuritySettings => Set<SecuritySettings>();

    /// <inheritdoc />
    protected override string Schema => SchemaName;

    /// <inheritdoc />
    protected override void ConfigureModule(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(IdentityDbContext).Assembly);
}
