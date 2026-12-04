// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="StockReservation"/> to its table.</summary>
internal sealed class StockReservationConfiguration : IEntityTypeConfiguration<StockReservation>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<StockReservation> builder)
    {
        builder.ToTable("stock_reservations", table => table.HasCheckConstraint("ck_stock_reservations_quantity", "quantity > 0"));
        builder.HasKey(reservation => new { reservation.SaleId, reservation.VariantId });
        builder.Property(reservation => reservation.Quantity).HasColumnType("numeric(19,3)");
        builder.HasIndex(reservation => new { reservation.BranchId, reservation.VariantId });
    }
}
