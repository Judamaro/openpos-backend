// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Infrastructure.Persistence.Configurations;

/// <summary>Maps the counter rows behind the order and receipt numbers.</summary>
internal sealed class DocumentCounterConfiguration : IEntityTypeConfiguration<DocumentCounterRow>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DocumentCounterRow> builder)
    {
        builder.ToTable("document_counters");
        builder.HasKey(counter => counter.Kind);
        builder.Property(counter => counter.Kind).HasMaxLength(20);
    }
}
