// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Configurations;

/// <summary>
/// EF Core mapping of payment (PAG-01). The table never stores card data: only the reference of the terminal voucher. After the insert, the only
/// column that changes is <c>status</c> (CAPTURED to REFUNDED when the sale is voided), which the migration enforces with column grants.
/// </summary>
internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("payments", table =>
        {
            table.HasCheckConstraint("ck_payments_status", "status IN ('CAPTURED','PENDING','FAILED','REFUNDED')");
            table.HasCheckConstraint("ck_payments_last4", "last4 ~ '^[0-9]{4}$'");
            table.HasCheckConstraint("ck_payments_amounts", "amount > 0 AND change_amount >= 0 AND (tendered_amount IS NULL OR tendered_amount >= amount)");
        });
        builder.HasKey(payment => payment.Id);
        builder.Property(payment => payment.Id).ValueGeneratedNever();
        builder.Property(payment => payment.MethodCode).IsRequired().HasMaxLength(60);
        builder.Property(payment => payment.MethodName).IsRequired().HasMaxLength(120);
        builder.Property(payment => payment.Kind).HasColumnName("kind_snapshot").HasUpperSnakeConversion(20);
        builder.Property(payment => payment.Status).HasUpperSnakeConversion(20);
        builder.Property(payment => payment.Amount).HasColumnType("numeric(19,4)");
        builder.Property(payment => payment.TenderedAmount).HasColumnType("numeric(19,4)");
        builder.Property(payment => payment.ChangeAmount).HasColumnType("numeric(19,4)");
        builder.Property(payment => payment.Reference).HasMaxLength(40);
        builder.Property(payment => payment.CardBrand).HasConversion(new UpperSnakeEnumConverter<CardBrand>()).HasMaxLength(20);
        builder.Property(payment => payment.Last4).HasMaxLength(4).IsFixedLength();
        builder.Property(payment => payment.ProviderTransactionId).HasMaxLength(100);

        builder.HasIndex(payment => new { payment.SaleId, payment.Position }).IsUnique();
        builder.HasIndex(payment => new { payment.CashSessionId, payment.Status });
        builder.HasIndex(payment => payment.MethodId);
    }
}
