// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenPos.Modules.Platform.Domain;

namespace OpenPos.Modules.Platform.Infrastructure.Persistence.Configurations;

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> b)
    {
        b.ToTable("outbox");
        b.HasKey(x => x.Id);
        b.Property(x => x.Type).IsRequired().HasMaxLength(200);
        b.Property(x => x.Payload).HasColumnType("jsonb").IsRequired();
        b.Property(x => x.Attempts).HasDefaultValue(0);
        b.Property(x => x.SchemaVersion).HasDefaultValue(1);
        b.HasIndex(x => new { x.OccurredAt, x.Id }).HasDatabaseName("ix_outbox_pending").HasFilter("dispatched_at IS NULL");
    }
}

internal sealed class InboxMessageConfiguration : IEntityTypeConfiguration<InboxMessage>
{
    public void Configure(EntityTypeBuilder<InboxMessage> b)
    {
        b.ToTable("inbox");
        b.HasKey(x => new { x.EventId, x.Handler });
        b.Property(x => x.Handler).IsRequired().HasMaxLength(300);
    }
}

internal sealed class IdempotencyKeyConfiguration : IEntityTypeConfiguration<IdempotencyKeyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyKeyRecord> b)
    {
        b.ToTable("idempotency_keys");
        b.HasKey(x => x.Key);
        b.Property(x => x.Key).HasMaxLength(100);
        b.Property(x => x.RequestHash).IsRequired().HasMaxLength(64);
        b.Property(x => x.ResponseBody).IsRequired();
        b.HasIndex(x => x.CreatedAt).HasDatabaseName("ix_idempotency_keys_created_at");
    }
}

/// <summary>
/// Model of the audit table. The physical table is partitioned by month and created with raw SQL in the migration
/// (EF cannot express <c>PARTITION BY RANGE</c>), so this mapping exists for querying and for the model snapshot only.
/// </summary>
internal sealed class AuditLogEntryConfiguration : IEntityTypeConfiguration<AuditLogEntry>
{
    public void Configure(EntityTypeBuilder<AuditLogEntry> b)
    {
        b.ToTable("audit_log");
        b.HasKey(x => new { x.Id, x.CreatedAt });
        b.Property(x => x.Seq).HasDefaultValueSql("nextval('platform.audit_log_seq')").ValueGeneratedOnAdd();
        b.Property(x => x.Action).IsRequired().HasMaxLength(200);
        b.Property(x => x.EntityType).HasMaxLength(100);
        b.Property(x => x.EntityId).HasMaxLength(200);
        b.Property(x => x.Before).HasColumnType("json");
        b.Property(x => x.After).HasColumnType("json");
        b.Property(x => x.PrevHash).IsRequired().HasMaxLength(64);
        b.Property(x => x.Hash).IsRequired().HasMaxLength(64);
        b.HasIndex(x => x.CreatedAt).HasDatabaseName("ix_audit_log_created_at");
        b.HasIndex(x => new { x.ActorId, x.CreatedAt }).HasDatabaseName("ix_audit_log_actor_id_created_at");
        b.HasIndex(x => new { x.EntityType, x.EntityId }).HasDatabaseName("ix_audit_log_entity_type_entity_id");
        b.HasIndex(x => x.Seq).HasDatabaseName("ix_audit_log_seq");
    }
}

internal sealed class SystemStateEntryConfiguration : IEntityTypeConfiguration<SystemStateEntry>
{
    public void Configure(EntityTypeBuilder<SystemStateEntry> b)
    {
        b.ToTable("system_state");
        b.HasKey(x => x.Key);
        b.Property(x => x.Key).HasMaxLength(100);
        b.Property(x => x.Value).IsRequired();
    }
}

internal sealed class AssetConfiguration : IEntityTypeConfiguration<Asset>
{
    public void Configure(EntityTypeBuilder<Asset> b)
    {
        b.ToTable("assets");
        b.HasKey(x => x.Id);
        b.Property(x => x.ContentType).IsRequired().HasMaxLength(100);
        b.Property(x => x.Sha256).IsRequired().HasMaxLength(64);
        b.Property(x => x.Path).IsRequired().HasMaxLength(300);
    }
}
