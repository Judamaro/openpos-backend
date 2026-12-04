// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Persistence.Configurations;

/// <summary>EF Core mapping of the append-only credit ledger (CLI-04 RN-2).</summary>
internal sealed class CustomerCreditEntryConfiguration : IEntityTypeConfiguration<CustomerCreditEntry>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CustomerCreditEntry> builder)
    {
        builder.ToTable(
            "customer_credit_entries",
            table =>
            {
                table.HasCheckConstraint("ck_customer_credit_entries_amount", "amount <> 0 AND (type = 'ADJUSTMENT' OR amount > 0)");
            });
        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Type).HasUpperSnakeConversion(20);
        builder.Property(entry => entry.Amount).HasColumnType("numeric(19,4)");
        builder.Property(entry => entry.BalanceAfter).HasColumnType("numeric(19,4)");
        builder.Property(entry => entry.Reference).HasMaxLength(500);
        builder.Property(entry => entry.Note).HasMaxLength(500);
        builder.HasIndex(entry => entry.CustomerId);

        // seq bigint GENERATED ALWAYS AS IDENTITY: never written by the application; it orders the ledger (UUIDv7 ids are not monotonic within a millisecond).
        builder.Property(entry => entry.Seq).UseIdentityAlwaysColumn().ValueGeneratedOnAdd();
        builder.HasIndex(entry => new { entry.CustomerId, entry.Seq }).IsUnique();

        // One charge and one reversal per sale: a retried complete or void never writes twice.
        builder.HasIndex(entry => new { entry.SaleId, entry.Type }).IsUnique().HasFilter("sale_id IS NOT NULL");
    }
}
