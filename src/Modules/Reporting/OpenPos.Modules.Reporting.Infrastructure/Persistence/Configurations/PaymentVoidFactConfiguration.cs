// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Infrastructure.Persistence.Configurations;

/// <summary>Maps <c>payments_void_facts</c>.</summary>
internal sealed class PaymentVoidFactConfiguration : IEntityTypeConfiguration<PaymentVoidFact>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<PaymentVoidFact> builder)
    {
        builder.ToTable("payments_void_facts");
        builder.HasKey(fact => new { fact.SaleDate, fact.VoidDate, fact.BranchId, fact.RegisterId, fact.CashierId, fact.MethodId });
        builder.Property(fact => fact.MethodName).IsRequired().HasMaxLength(120);
        builder.Property(fact => fact.Amount).HasColumnType("numeric(19,4)");
        builder.Property(fact => fact.Count).HasColumnName("payment_count");
        builder.HasIndex(fact => fact.VoidDate);
    }
}
