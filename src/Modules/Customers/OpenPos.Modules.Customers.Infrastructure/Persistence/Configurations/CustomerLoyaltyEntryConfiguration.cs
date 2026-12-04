// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Persistence.Configurations;

/// <summary>EF Core mapping of the append-only loyalty ledger (CLI-03 RN-2).</summary>
internal sealed class CustomerLoyaltyEntryConfiguration : IEntityTypeConfiguration<CustomerLoyaltyEntry>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CustomerLoyaltyEntry> builder)
    {
        builder.ToTable(
            "customer_loyalty_entries",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_customer_loyalty_entries_points",
                    "points <> 0 AND (type = 'ADJUSTMENT' OR (type IN ('EARN', 'REFUND') AND points > 0) OR (type IN ('REDEEM', 'REVERSAL') AND points < 0))");
            });
        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Type).HasUpperSnakeConversion(20);
        builder.Property(entry => entry.Note).HasMaxLength(500);
        builder.HasIndex(entry => entry.CustomerId);

        // One line of each kind per sale: a retried complete or void never writes twice.
        builder.HasIndex(entry => new { entry.SaleId, entry.Type }).IsUnique().HasFilter("sale_id IS NOT NULL");
    }
}
