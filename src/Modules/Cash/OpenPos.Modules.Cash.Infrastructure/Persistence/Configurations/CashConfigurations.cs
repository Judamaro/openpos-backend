// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Cash.Domain;

namespace OpenPos.Modules.Cash.Infrastructure.Persistence.Configurations;

/// <summary>JSON text of a cash breakdown: <c>{"50000": 2, "20000": 1}</c>.</summary>
internal sealed class BreakdownConverter() : ValueConverter<CashBreakdown?, string?>(
    value => value == null ? null : JsonSerializer.Serialize(value.Counts.ToDictionary(c => c.Key.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture), c => c.Value), (JsonSerializerOptions?)null),
    text => FromJson(text))
{
    private static CashBreakdown? FromJson(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var counts = JsonSerializer.Deserialize<Dictionary<string, int>>(text) ?? [];
        return CashBreakdown.Create(counts.Select(c => (decimal.Parse(c.Key, System.Globalization.CultureInfo.InvariantCulture), c.Value))).Value;
    }
}

/// <summary>JSON text of the method counts declared at closing: <c>[{"method_id": "...", "amount": 1000}]</c>.</summary>
internal sealed class MethodCountsConverter() : ValueConverter<IReadOnlyList<MethodCount>, string>(
    value => JsonSerializer.Serialize(value.Select(c => new MethodCountJson(c.MethodId, c.Amount)).ToList(), (JsonSerializerOptions?)null),
    text => FromJson(text))
{
    private static IReadOnlyList<MethodCount> FromJson(string text) =>
        [.. (JsonSerializer.Deserialize<List<MethodCountJson>>(text) ?? []).Select(c => new MethodCount(c.MethodId, c.Amount))];

    private sealed record MethodCountJson(Guid MethodId, decimal Amount);
}

internal sealed class PaymentMethodConfiguration : IEntityTypeConfiguration<PaymentMethod>
{
    public void Configure(EntityTypeBuilder<PaymentMethod> b)
    {
        b.ToTable("payment_methods");
        b.HasKey(x => x.Id);
        b.Ignore(x => x.DomainEvents);
        b.Ignore(x => x.IsActive);
        b.Property(x => x.Code).IsRequired().HasMaxLength(40);
        b.Property(x => x.Name).IsRequired().HasMaxLength(80);
        b.Property(x => x.Kind).HasUpperSnakeConversion(20);
        b.Property(x => x.PluginProvider).HasMaxLength(60);
        b.Property(x => x.Status).HasUpperSnakeConversion(20);
        b.Property(x => x.BranchIds).HasColumnType("uuid[]");
        b.HasIndex(x => x.Code).IsUnique();
    }
}

internal sealed class CashSessionConfiguration : IEntityTypeConfiguration<CashSession>
{
    public void Configure(EntityTypeBuilder<CashSession> b)
    {
        b.ToTable("cash_sessions");
        b.HasKey(x => x.Id);
        b.Ignore(x => x.DomainEvents);
        b.Ignore(x => x.IsDeclared);
        b.Ignore(x => x.IsOpen);
        b.Property(x => x.Status).HasUpperSnakeConversion(20);
        b.Property(x => x.OpeningFloat).HasColumnType("numeric(19,4)");
        b.Property(x => x.OpeningBreakdown).HasColumnType("jsonb").HasConversion(new BreakdownConverter());
        b.Property(x => x.SuggestedFloat).HasColumnType("numeric(19,4)");
        b.Property(x => x.OpeningNote).HasMaxLength(500);
        b.Property(x => x.ClosingTolerance).HasColumnType("numeric(19,4)");
        b.Property(x => x.CountedCash).HasColumnType("numeric(19,4)");
        b.Property(x => x.ClosingBreakdown).HasColumnType("jsonb").HasConversion(new BreakdownConverter());
        b.Property(x => x.FloatLeft).HasColumnType("numeric(19,4)");
        b.Property(x => x.DeclaredMethodCounts).HasColumnType("jsonb").HasConversion(
            new MethodCountsConverter(),
            new ValueComparer<IReadOnlyList<MethodCount>>(
                (a, c) => a != null && c != null && a.SequenceEqual(c),
                v => v.Aggregate(0, (hash, item) => HashCode.Combine(hash, item)),
                v => v.ToList()));
        b.Property(x => x.ExpectedCash).HasColumnType("numeric(19,4)");
        b.Property(x => x.CashDifference).HasColumnType("numeric(19,4)");
        b.Property(x => x.ClosingNote).HasMaxLength(500);

        // CAJ-01 RN-1: at most one OPEN or CLOSING session per register.
        b.HasIndex(x => x.RegisterId).IsUnique().HasFilter("status IN ('OPEN', 'CLOSING')");
        b.HasIndex(x => new { x.RegisterId, x.Number }).IsUnique();
        b.HasIndex(x => x.OpenedAt);
        b.HasIndex(x => new { x.OpenedBy, x.OpenedAt });
    }
}

internal sealed class CashSessionMethodTotalConfiguration : IEntityTypeConfiguration<CashSessionMethodTotal>
{
    public void Configure(EntityTypeBuilder<CashSessionMethodTotal> b)
    {
        b.ToTable("cash_session_method_totals");
        b.HasKey(x => new { x.SessionId, x.PaymentMethodId });
        b.Property(x => x.ExpectedAmount).HasColumnType("numeric(19,4)");
        b.Property(x => x.CountedAmount).HasColumnType("numeric(19,4)");
        b.Property(x => x.Difference).HasColumnType("numeric(19,4)");
    }
}

internal sealed class CashSessionEntryConfiguration : IEntityTypeConfiguration<CashSessionEntry>
{
    public void Configure(EntityTypeBuilder<CashSessionEntry> b)
    {
        b.ToTable("cash_session_entries", t => t.HasCheckConstraint("ck_cash_session_entries_amount", "amount > 0"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Type).HasUpperSnakeConversion(20);
        b.Property(x => x.KindSnapshot).HasUpperSnakeConversion(20);
        b.Property(x => x.Amount).HasColumnType("numeric(19,4)");
        b.Property(x => x.SourceType).IsRequired().HasMaxLength(20);
        b.HasIndex(x => x.SessionId);
        b.HasIndex(x => x.PaymentMethodId);

        // Idempotency per sale (or movement): the same line is never recorded twice.
        b.HasIndex(x => new { x.SourceType, x.SourceId, x.Type, x.Seq }).IsUnique();
    }
}

internal sealed class CashMovementConfiguration : IEntityTypeConfiguration<CashMovement>
{
    public void Configure(EntityTypeBuilder<CashMovement> b)
    {
        b.ToTable("cash_movements", t => t.HasCheckConstraint("ck_cash_movements_amount", "amount > 0"));
        b.HasKey(x => x.Id);
        b.Ignore(x => x.InverseType);
        b.Property(x => x.Type).HasUpperSnakeConversion(10);
        b.Property(x => x.Amount).HasColumnType("numeric(19,4)");
        b.Property(x => x.ReasonCode).IsRequired().HasMaxLength(30);
        b.Property(x => x.Note).HasMaxLength(500);
        b.Property(x => x.ReferenceType).HasMaxLength(40);
        b.HasIndex(x => new { x.SessionId, x.Number }).IsUnique();
        b.HasIndex(x => x.ReversesId).IsUnique().HasFilter("reverses_id IS NOT NULL");
    }
}

internal sealed class CashMovementReasonConfiguration : IEntityTypeConfiguration<CashMovementReason>
{
    public void Configure(EntityTypeBuilder<CashMovementReason> b)
    {
        b.ToTable("cash_movement_reasons");
        b.HasKey(x => x.Code);
        b.Ignore(x => x.IsActive);
        b.Property(x => x.Code).HasMaxLength(30);
        b.Property(x => x.Name).IsRequired().HasMaxLength(80);
        b.Property(x => x.Direction).HasUpperSnakeConversion(10);
        b.Property(x => x.Status).HasUpperSnakeConversion(20);
    }
}

internal sealed class RegisterCashSettingsConfiguration : IEntityTypeConfiguration<RegisterCashSettings>
{
    public void Configure(EntityTypeBuilder<RegisterCashSettings> b)
    {
        b.ToTable("register_cash_settings");
        b.HasKey(x => x.Id);
        b.Ignore(x => x.RegisterId);
        b.Ignore(x => x.DomainEvents);
        b.Property(x => x.Id).HasColumnName("register_id");
        b.Property(x => x.OpeningDifferenceThreshold).HasColumnType("numeric(19,4)");
        b.Property(x => x.ClosingTolerance).HasColumnType("numeric(19,4)");
        b.Property(x => x.WithdrawalApprovalThreshold).HasColumnType("numeric(19,4)");
    }
}

internal sealed class CashSessionCounterConfiguration : IEntityTypeConfiguration<CashSessionCounterRow>
{
    public void Configure(EntityTypeBuilder<CashSessionCounterRow> b)
    {
        b.ToTable("cash_session_counters");
        b.HasKey(x => x.RegisterId);
    }
}
