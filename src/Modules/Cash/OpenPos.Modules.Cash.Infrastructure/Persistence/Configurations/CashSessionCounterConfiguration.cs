// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Infrastructure.Persistence.Configurations;

internal sealed class CashSessionCounterConfiguration : IEntityTypeConfiguration<CashSessionCounterRow>
{
    public void Configure(EntityTypeBuilder<CashSessionCounterRow> b)
    {
        b.ToTable("cash_session_counters");
        b.HasKey(entity => entity.RegisterId);
    }
}
