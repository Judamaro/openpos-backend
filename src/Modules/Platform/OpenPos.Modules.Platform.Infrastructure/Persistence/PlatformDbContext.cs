// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Persistence;

/// <summary>DbContext of the <c>platform</c> schema: outbox, inbox, idempotency keys, audit log, assets, system state, backups and audit archives.</summary>
/// <param name="options">The options of the context.</param>
/// <param name="services">The shared services of module contexts (interceptors, tenant data), absent at design time.</param>
internal sealed class PlatformDbContext(DbContextOptions<PlatformDbContext> options, ModuleDbContextServices? services = null)
    : ModuleDbContext(options, services)
{
    /// <summary>Name of the database schema of the module.</summary>
    public const string SchemaName = "platform";

    /// <summary>Gets the integration events waiting to be dispatched.</summary>
    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();

    /// <summary>Gets the events already processed by each consumer.</summary>
    public DbSet<InboxMessage> Inbox => Set<InboxMessage>();

    /// <summary>Gets the stored responses of idempotent requests.</summary>
    public DbSet<IdempotencyKeyRecord> IdempotencyKeys => Set<IdempotencyKeyRecord>();

    /// <summary>Gets the entries of the audit hash chain.</summary>
    public DbSet<AuditLogEntry> AuditLog => Set<AuditLogEntry>();

    /// <summary>Gets the system flags.</summary>
    public DbSet<SystemStateEntry> SystemState => Set<SystemStateEntry>();

    /// <summary>Gets the registry of stored binary assets.</summary>
    public DbSet<Asset> Assets => Set<Asset>();

    /// <summary>Gets the backups of the installation.</summary>
    public DbSet<Backup> Backups => Set<Backup>();

    /// <summary>Gets the backup configuration (a single row).</summary>
    public DbSet<BackupSettings> BackupSettings => Set<BackupSettings>();

    /// <summary>Gets the audit archives made after the retention window.</summary>
    public DbSet<AuditArchive> AuditArchives => Set<AuditArchive>();

    /// <summary>Gets the rate limit counters shared by every API replica.</summary>
    public DbSet<RateLimitCounter> RateLimitCounters => Set<RateLimitCounter>();

    /// <inheritdoc />
    protected override string Schema => SchemaName;

    /// <inheritdoc />
    protected override void ConfigureModule(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PlatformDbContext).Assembly);
}
