// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Infrastructure.Persistence.Configurations;

internal sealed class CashSessionEntryConfiguration : IEntityTypeConfiguration<CashSessionEntry>
{
    public void Configure(EntityTypeBuilder<CashSessionEntry> b)
    {
        b.ToTable("cash_session_entries", item => item.HasCheckConstraint("ck_cash_session_entries_amount", "amount > 0"));
        b.HasKey(entity => entity.Id);
        b.Property(entity => entity.Type).HasUpperSnakeConversion(20);
        b.Property(entity => entity.KindSnapshot).HasUpperSnakeConversion(20);
        b.Property(entity => entity.Amount).HasColumnType("numeric(19,4)");
        b.Property(entity => entity.SourceType).IsRequired().HasMaxLength(20);
        b.HasIndex(entity => entity.SessionId);
        b.HasIndex(entity => entity.PaymentMethodId);

        // Idempotency per sale (or movement): the same line is never recorded twice.
        b.HasIndex(entity => new { entity.SourceType, entity.SourceId, entity.Type, entity.Seq }).IsUnique();
    }
}
