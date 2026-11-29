// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="AdjustmentReason"/> to its table.</summary>
internal sealed class AdjustmentReasonConfiguration : IEntityTypeConfiguration<AdjustmentReason>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AdjustmentReason> builder)
    {
        builder.ToTable("adjustment_reasons");
        builder.HasKey(reason => reason.Code);
        builder.Property(reason => reason.Code).HasMaxLength(30);
        builder.Property(reason => reason.Name).IsRequired().HasMaxLength(100);
        builder.Property(reason => reason.Direction).HasUpperSnakeConversion(10);
        builder.Property(reason => reason.IsActive).HasColumnName("status").HasMaxLength(20).HasConversion(active => active ? "ACTIVE" : "INACTIVE", status => status == "ACTIVE");
    }
}
