// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Infrastructure.Persistence.Configurations;

internal sealed class RegisterCashSettingsConfiguration : IEntityTypeConfiguration<RegisterCashSettings>
{
    public void Configure(EntityTypeBuilder<RegisterCashSettings> b)
    {
        b.ToTable("register_cash_settings");
        b.HasKey(entity => entity.Id);
        b.Ignore(entity => entity.RegisterId);
        b.Ignore(entity => entity.DomainEvents);
        b.Property(entity => entity.Id).HasColumnName("register_id");
        b.Property(entity => entity.OpeningDifferenceThreshold).HasColumnType("numeric(19,4)");
        b.Property(entity => entity.ClosingTolerance).HasColumnType("numeric(19,4)");
        b.Property(entity => entity.WithdrawalApprovalThreshold).HasColumnType("numeric(19,4)");
    }
}
