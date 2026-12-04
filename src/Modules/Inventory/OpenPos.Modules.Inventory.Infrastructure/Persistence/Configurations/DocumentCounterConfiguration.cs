// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Persistence.Configurations;

/// <summary>Maps the counter rows behind count and transfer numbers.</summary>
internal sealed class DocumentCounterConfiguration : IEntityTypeConfiguration<DocumentCounterRow>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DocumentCounterRow> builder)
    {
        builder.ToTable("stock_document_counters");
        builder.HasKey(counter => new { counter.Kind, counter.ScopeId });
        builder.Property(counter => counter.Kind).HasMaxLength(20);
        builder.Property(counter => counter.ScopeId).ValueGeneratedNever();
    }
}
