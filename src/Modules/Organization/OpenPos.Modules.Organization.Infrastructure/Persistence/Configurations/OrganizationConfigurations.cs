// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Organization.Domain;
using OpenPos.SharedKernel.ValueObjects;

namespace OpenPos.Modules.Organization.Infrastructure.Persistence.Configurations;

internal sealed class BusinessSettingsConfiguration : IEntityTypeConfiguration<BusinessSettings>
{
    public void Configure(EntityTypeBuilder<BusinessSettings> b)
    {
        b.ToTable("business_settings");
        b.HasKey(x => x.Id);
        b.Ignore(x => x.DomainEvents);
        b.Ignore(x => x.IsCurrencyLocked);
        b.Property(x => x.LegalName).IsRequired().HasMaxLength(200);
        b.Property(x => x.TradeName).HasMaxLength(200);
        b.Property(x => x.TaxId).IsRequired().HasMaxLength(30);
        b.Property(x => x.Address).HasMaxLength(300);
        b.Property(x => x.City).HasMaxLength(100);
        b.Property(x => x.CountryCode).IsRequired().HasMaxLength(2).IsFixedLength();
        b.Property(x => x.BaseCurrency).IsRequired().HasMaxLength(3).IsFixedLength();
        b.Property(x => x.Timezone).IsRequired().HasMaxLength(64);
        b.Property(x => x.Locale).IsRequired().HasMaxLength(20);
        b.Property(x => x.RoundingMode).HasUpperSnakeConversion(20);
        b.Property(x => x.CashRoundingIncrement).HasColumnType("numeric(19,4)");
        b.Property(x => x.PricesIncludeTax).HasDefaultValue(true);
        b.Property(x => x.RequireDiscountReason).HasDefaultValue(true);
        b.HasOne<CurrencyEntry>().WithMany().HasForeignKey(x => x.BaseCurrency).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CurrencyConfiguration : IEntityTypeConfiguration<CurrencyEntry>
{
    public void Configure(EntityTypeBuilder<CurrencyEntry> b)
    {
        b.ToTable("currencies");
        b.HasKey(x => x.Code);
        b.Property(x => x.Code).HasMaxLength(3).IsFixedLength();
        b.Property(x => x.Name).IsRequired().HasMaxLength(100);
        b.Property(x => x.Symbol).IsRequired().HasMaxLength(10);
    }
}

internal sealed class CurrencyDenominationConfiguration : IEntityTypeConfiguration<CurrencyDenomination>
{
    public void Configure(EntityTypeBuilder<CurrencyDenomination> b)
    {
        b.ToTable("currency_denominations");
        b.HasKey(x => x.Id);
        b.Property(x => x.CurrencyCode).IsRequired().HasMaxLength(3).IsFixedLength();
        b.Property(x => x.Value).HasColumnType("numeric(19,4)");
        b.Property(x => x.Kind).HasUpperSnakeConversion(10);
        b.HasIndex(x => new { x.CurrencyCode, x.Value, x.Kind }).IsUnique();
        b.HasOne<CurrencyEntry>().WithMany().HasForeignKey(x => x.CurrencyCode).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class BranchConfiguration : IEntityTypeConfiguration<Branch>
{
    public void Configure(EntityTypeBuilder<Branch> b)
    {
        b.ToTable("branches");
        b.HasKey(x => x.Id);
        b.Ignore(x => x.DomainEvents);
        b.Property(x => x.Code).IsRequired().HasMaxLength(30);
        b.Property(x => x.Name).IsRequired().HasMaxLength(200);
        b.Property(x => x.Address).HasMaxLength(300);
        b.Property(x => x.Phone).HasMaxLength(40);
        b.Property(x => x.Timezone).HasMaxLength(64);
        b.Property(x => x.FiscalEstablishmentCode).HasMaxLength(30);
        b.Property(x => x.Status).HasUpperSnakeConversion(20);
        b.HasIndex(x => x.Code).IsUnique();
        b.HasIndex(x => x.IsMain).IsUnique().HasFilter("is_main");
    }
}

internal sealed class RegisterConfiguration : IEntityTypeConfiguration<Register>
{
    public void Configure(EntityTypeBuilder<Register> b)
    {
        b.ToTable("registers", t => t.HasCheckConstraint("ck_registers_next_ticket_number", "next_ticket_number >= 1"));
        b.HasKey(x => x.Id);
        b.Ignore(x => x.DomainEvents);
        b.Property(x => x.Code).IsRequired().HasMaxLength(30);
        b.Property(x => x.Name).IsRequired().HasMaxLength(100);
        b.Property(x => x.TicketPrefix).IsRequired().HasMaxLength(10);
        b.Property(x => x.Status).HasUpperSnakeConversion(20);
        b.HasIndex(x => new { x.BranchId, x.Code }).IsUnique();
        b.HasIndex(x => x.TicketPrefix).IsUnique();
        b.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TerminalConfiguration : IEntityTypeConfiguration<Terminal>
{
    public void Configure(EntityTypeBuilder<Terminal> b)
    {
        b.ToTable("terminals");
        b.HasKey(x => x.Id);
        b.Ignore(x => x.DomainEvents);
        b.Ignore(x => x.IsActive);
        b.Property(x => x.Name).IsRequired().HasMaxLength(100);
        b.Property(x => x.DeviceTokenHash).IsRequired().HasMaxLength(64);
        b.Property(x => x.Platform).IsRequired().HasMaxLength(50);
        b.Property(x => x.AppVersion).HasMaxLength(50);
        b.Property(x => x.Status).HasUpperSnakeConversion(20);
        b.HasIndex(x => x.DeviceTokenHash).IsUnique();
        b.HasOne<Register>().WithMany().HasForeignKey(x => x.RegisterId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TerminalPairingCodeConfiguration : IEntityTypeConfiguration<TerminalPairingCode>
{
    public void Configure(EntityTypeBuilder<TerminalPairingCode> b)
    {
        b.ToTable("terminal_pairing_codes");
        b.HasKey(x => x.CodeHash);
        b.Property(x => x.CodeHash).HasMaxLength(64);
        b.HasIndex(x => x.ExpiresAt);
        b.HasOne<Register>().WithMany().HasForeignKey(x => x.RegisterId).OnDelete(DeleteBehavior.Cascade);
    }
}
