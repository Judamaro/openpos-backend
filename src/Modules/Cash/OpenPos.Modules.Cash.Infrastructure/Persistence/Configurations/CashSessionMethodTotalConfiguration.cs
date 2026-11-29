// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Infrastructure.Persistence.Configurations;

internal sealed class CashSessionMethodTotalConfiguration : IEntityTypeConfiguration<CashSessionMethodTotal>
{
    public void Configure(EntityTypeBuilder<CashSessionMethodTotal> b)
    {
        b.ToTable("cash_session_method_totals");
        b.HasKey(entity => new { entity.SessionId, entity.PaymentMethodId });
        b.Property(entity => entity.ExpectedAmount).HasColumnType("numeric(19,4)");
        b.Property(entity => entity.CountedAmount).HasColumnType("numeric(19,4)");
        b.Property(entity => entity.Difference).HasColumnType("numeric(19,4)");
    }
}
