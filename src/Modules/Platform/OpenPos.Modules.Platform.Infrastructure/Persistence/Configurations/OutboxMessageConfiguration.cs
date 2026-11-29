// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="OutboxMessage" /> to <c>platform.outbox</c>.</summary>
internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("outbox");
        builder.HasKey(message => message.Id);
        builder.Property(message => message.Type).IsRequired().HasMaxLength(200);
        builder.Property(message => message.Payload).HasColumnType("jsonb").IsRequired();
        builder.Property(message => message.Attempts).HasDefaultValue(0);
        builder.Property(message => message.SchemaVersion).HasDefaultValue(1);
        builder.HasIndex(message => new { message.OccurredAt, message.Id }).HasDatabaseName("ix_outbox_pending").HasFilter("dispatched_at IS NULL");
    }
}
