// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Platform.Domain;

namespace OpenPos.Modules.Platform.Infrastructure.Persistence;

/// <summary>DbContext of the <c>platform</c> schema: outbox, inbox, idempotency keys, audit log and system state.</summary>
public sealed class PlatformDbContext(DbContextOptions<PlatformDbContext> options, ModuleDbContextServices? services = null)
    : ModuleDbContext(options, services)
{
    public const string SchemaName = "platform";

    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();

    public DbSet<InboxMessage> Inbox => Set<InboxMessage>();

    public DbSet<IdempotencyKeyRecord> IdempotencyKeys => Set<IdempotencyKeyRecord>();

    public DbSet<AuditLogEntry> AuditLog => Set<AuditLogEntry>();

    public DbSet<SystemStateEntry> SystemState => Set<SystemStateEntry>();

    public DbSet<Asset> Assets => Set<Asset>();

    protected override string Schema => SchemaName;

    protected override void ConfigureModule(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PlatformDbContext).Assembly);
}
