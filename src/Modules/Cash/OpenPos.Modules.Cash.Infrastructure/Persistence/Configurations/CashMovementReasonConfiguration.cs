// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Infrastructure.Persistence.Configurations;

internal sealed class CashMovementReasonConfiguration : IEntityTypeConfiguration<CashMovementReason>
{
    public void Configure(EntityTypeBuilder<CashMovementReason> b)
    {
        b.ToTable("cash_movement_reasons");
        b.HasKey(entity => entity.Code);
        b.Ignore(entity => entity.IsActive);
        b.Property(entity => entity.Code).HasMaxLength(30);
        b.Property(entity => entity.Name).IsRequired().HasMaxLength(80);
        b.Property(entity => entity.Direction).HasUpperSnakeConversion(10);
        b.Property(entity => entity.Status).HasUpperSnakeConversion(20);
    }
}
