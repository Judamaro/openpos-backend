// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Persistence.Configurations;

/// <summary>
/// Model of the audit table. The physical table is partitioned by month and created with raw SQL in the migration
/// (EF cannot express <c>PARTITION BY RANGE</c>), so this mapping exists for querying and for the model snapshot only.
/// </summary>
internal sealed class AuditLogEntryConfiguration : IEntityTypeConfiguration<AuditLogEntry>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AuditLogEntry> builder)
    {
        builder.ToTable("audit_log");
        builder.HasKey(entry => new { entry.Id, entry.CreatedAt });
        builder.Property(entry => entry.Seq).HasDefaultValueSql("nextval('platform.audit_log_seq')").ValueGeneratedOnAdd();
        builder.Property(entry => entry.Action).IsRequired().HasMaxLength(200);
        builder.Property(entry => entry.EntityType).HasMaxLength(100);
        builder.Property(entry => entry.EntityId).HasMaxLength(200);
        builder.Property(entry => entry.Before).HasColumnType("json");
        builder.Property(entry => entry.After).HasColumnType("json");
        builder.Property(entry => entry.PrevHash).IsRequired().HasMaxLength(64);
        builder.Property(entry => entry.Hash).IsRequired().HasMaxLength(64);
        builder.HasIndex(entry => entry.CreatedAt).HasDatabaseName("ix_audit_log_created_at");
        builder.HasIndex(entry => new { entry.ActorId, entry.CreatedAt }).HasDatabaseName("ix_audit_log_actor_id_created_at");
        builder.HasIndex(entry => new { entry.EntityType, entry.EntityId }).HasDatabaseName("ix_audit_log_entity_type_entity_id");
        builder.HasIndex(entry => entry.Seq).HasDatabaseName("ix_audit_log_seq");
    }
}
