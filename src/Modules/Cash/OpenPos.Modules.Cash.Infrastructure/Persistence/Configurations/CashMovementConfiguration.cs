// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Infrastructure.Persistence.Configurations;

internal sealed class CashMovementConfiguration : IEntityTypeConfiguration<CashMovement>
{
    public void Configure(EntityTypeBuilder<CashMovement> b)
    {
        b.ToTable("cash_movements", item => item.HasCheckConstraint("ck_cash_movements_amount", "amount > 0"));
        b.HasKey(entity => entity.Id);
        b.Ignore(entity => entity.InverseType);
        b.Property(entity => entity.Type).HasUpperSnakeConversion(10);
        b.Property(entity => entity.Amount).HasColumnType("numeric(19,4)");
        b.Property(entity => entity.ReasonCode).IsRequired().HasMaxLength(30);
        b.Property(entity => entity.Note).HasMaxLength(500);
        b.Property(entity => entity.ReferenceType).HasMaxLength(40);
        b.HasIndex(entity => new { entity.SessionId, entity.Number }).IsUnique();
        b.HasIndex(entity => entity.ReversesId).IsUnique().HasFilter("reverses_id IS NOT NULL");
    }
}
