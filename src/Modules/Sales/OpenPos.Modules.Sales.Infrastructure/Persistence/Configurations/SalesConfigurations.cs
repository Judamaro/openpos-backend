// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Configurations;

/// <summary>jsonb of the tax profile snapshot of a line (CFG-05 RN-5): the rates in application order, exactly as they were applied.</summary>
internal sealed class TaxProfileSnapshotConverter() : ValueConverter<TaxProfileSnapshot, string>(
    value => ToJson(value),
    text => FromJson(text))
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    internal static string ToJson(TaxProfileSnapshot value) =>
        JsonSerializer.Serialize(
            new SnapshotJson(
                value.ProfileId,
                value.ProfileName,
                value.Source,
                [.. value.Rules.Select((rule, index) => new RuleJson(rule.RateId, rule.Name, rule.Type == TaxRateType.FixedPerUnit ? "FIXED_PER_UNIT" : "PERCENT", rule.Rate, rule.IsCompound, rule.FiscalCode, index + 1))]),
            Options);

    internal static TaxProfileSnapshot FromJson(string text)
    {
        var json = JsonSerializer.Deserialize<SnapshotJson>(text, Options)!;
        return new TaxProfileSnapshot(
            json.ProfileId,
            json.ProfileName,
            json.Source,
            [.. json.Rates.OrderBy(rule => rule.Sequence).Select(rule => new TaxRuleInput(rule.RateId, rule.Name, rule.Type == "FIXED_PER_UNIT" ? TaxRateType.FixedPerUnit : TaxRateType.Percent, rule.Rate, rule.IsCompound, rule.FiscalCode))]);
    }

    /// <summary>The snapshot json.</summary>
    /// <param name="ProfileId">The profile identifier.</param>
    /// <param name="ProfileName">The profile name.</param>
    /// <param name="Source">The source.</param>
    /// <param name="Rates">The rates.</param>
    private sealed record SnapshotJson(Guid? ProfileId, string? ProfileName, string? Source, List<RuleJson> Rates);

    /// <summary>The rule json.</summary>
    /// <param name="RateId">The rate identifier.</param>
    /// <param name="Name">The name.</param>
    /// <param name="Type">The type.</param>
    /// <param name="Rate">The rate.</param>
    /// <param name="IsCompound">Whether it is compound.</param>
    /// <param name="FiscalCode">The fiscal code.</param>
    /// <param name="Sequence">The sequence.</param>
    private sealed record RuleJson(Guid RateId, string Name, string Type, decimal Rate, bool IsCompound, string? FiscalCode, int Sequence);
}

/// <summary>The nullable discount kind converter.</summary>
internal sealed class NullableDiscountKindConverter() : ValueConverter<DiscountKind?, string?>(
    kind => kind == null ? null : kind.ToString()!.ToUpperInvariant(),
    text => text == null ? null : Enum.Parse<DiscountKind>(text, true));

/// <summary>EF Core mapping of sale.</summary>
internal sealed class SaleConfiguration : IEntityTypeConfiguration<Sale>
{
    public void Configure(EntityTypeBuilder<Sale> builder)
    {
        builder.ToTable("sales", table =>
        {
            table.HasCheckConstraint(
                "ck_sales_status",
                "status IN ('DRAFT','PARKED','SPLIT','PARTIALLY_PAID','COMPLETED','DISCARDED','VOIDED','VOID_PENDING_FISCAL')");
            table.HasCheckConstraint("ck_sales_totals", "total >= 0 AND subtotal >= 0 AND tax_total >= 0 AND discount_total >= 0");
        });
        builder.HasKey(sale => sale.Id);
        builder.Property(sale => sale.Id).ValueGeneratedNever();
        builder.Ignore(sale => sale.DomainEvents);
        builder.Ignore(sale => sale.IsEditable);
        builder.Ignore(sale => sale.HasDocumentDiscount);
        builder.Ignore(sale => sale.TaxBreakdown);
        builder.Ignore(sale => sale.Payable);
        builder.Property(sale => sale.Status).HasUpperSnakeConversion(30);
        builder.Property(sale => sale.TicketNumber).HasMaxLength(40);
        builder.Property(sale => sale.Currency).IsRequired().HasMaxLength(10);
        builder.Property(sale => sale.RoundingModeSnapshot).HasUpperSnakeConversion(20);
        builder.Property(sale => sale.Subtotal).HasColumnType("numeric(19,4)");
        builder.Property(sale => sale.DiscountTotal).HasColumnType("numeric(19,4)");
        builder.Property(sale => sale.TaxTotal).HasColumnType("numeric(19,4)");
        builder.Property(sale => sale.Total).HasColumnType("numeric(19,4)");
        builder.Property(sale => sale.RoundingAdjustment).HasColumnType("numeric(19,4)");
        builder.Property(sale => sale.PaidTotal).HasColumnType("numeric(19,4)");
        builder.Property(sale => sale.ChangeTotal).HasColumnType("numeric(19,4)");
        builder.Property(sale => sale.Note).HasMaxLength(500);
        builder.Property(sale => sale.VoidReason).HasMaxLength(40);
        builder.Property(sale => sale.VoidNote).HasMaxLength(500);
        builder.Property(sale => sale.PrintStatus).IsRequired().HasMaxLength(20);
        builder.Property(sale => sale.DocDiscountType).HasConversion(new NullableDiscountKindConverter()).HasMaxLength(10);
        builder.Property(sale => sale.DocDiscountValue).HasColumnType("numeric(19,4)");
        builder.Property(sale => sale.DocDiscountReason).HasMaxLength(40);
        builder.Property(sale => sale.DocDiscountAmount).HasColumnType("numeric(19,4)");

        builder.HasMany(sale => sale.Lines).WithOne().HasForeignKey(line => line.SaleId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(sale => sale.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(sale => new { sale.CashSessionId, sale.Status });
        builder.HasIndex(sale => new { sale.CustomerId, sale.CompletedAt }).IsDescending(false, true);
        builder.HasIndex(sale => new { sale.BranchId, sale.CompletedAt });
        builder.HasIndex(sale => new { sale.RegisterId, sale.TicketNumber }).IsUnique().HasFilter("ticket_number IS NOT NULL");
        builder.HasIndex(sale => sale.LastActivityAt).HasFilter("status = 'DRAFT'");
    }
}

/// <summary>EF Core mapping of sale line.</summary>
internal sealed class SaleLineConfiguration : IEntityTypeConfiguration<SaleLine>
{
    public void Configure(EntityTypeBuilder<SaleLine> builder)
    {
        builder.ToTable("sale_lines", table =>
        {
            table.HasCheckConstraint("ck_sale_lines_quantity", "quantity > 0 AND quantity <= 99999");
            table.HasCheckConstraint("ck_sale_lines_amounts", "unit_price >= 0 AND total >= 0 AND net_amount >= 0 AND tax_amount >= 0");
        });
        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).ValueGeneratedNever();
        builder.Ignore(line => line.HasLineDiscount);
        builder.Ignore(line => line.EffectiveDiscountPercent);
        builder.Property(line => line.Sku).HasColumnName("sku_snapshot").IsRequired().HasMaxLength(64);
        builder.Property(line => line.Name).HasColumnName("name_snapshot").IsRequired().HasMaxLength(200);
        builder.Property(line => line.SellBy).HasUpperSnakeConversion(10);
        builder.Property(line => line.Uom).HasMaxLength(20);
        builder.Property(line => line.Quantity).HasColumnType("numeric(19,3)");
        builder.Property(line => line.UnitPrice).HasColumnType("numeric(19,4)");
        builder.Property(line => line.UnitCostSnapshot).HasColumnType("numeric(19,4)");
        builder.Property(line => line.DiscountType).HasConversion(new NullableDiscountKindConverter()).HasMaxLength(10);
        builder.Property(line => line.DiscountValue).HasColumnType("numeric(19,4)");
        builder.Property(line => line.DiscountReasonCode).HasMaxLength(40);
        builder.Property(line => line.Note).HasMaxLength(200);
        builder.Property(line => line.GrossAmount).HasColumnType("numeric(19,4)");
        builder.Property(line => line.DiscountAmount).HasColumnType("numeric(19,4)");
        builder.Property(line => line.DocumentDiscountShare).HasColumnType("numeric(19,4)");
        builder.Property(line => line.NetAmount).HasColumnType("numeric(19,4)");
        builder.Property(line => line.TaxAmount).HasColumnType("numeric(19,4)");
        builder.Property(line => line.Total).HasColumnType("numeric(19,4)");
        builder.Property(line => line.TaxProfile).HasColumnName("tax_profile_snapshot").HasColumnType("jsonb").HasConversion(
            new TaxProfileSnapshotConverter(),
            new ValueComparer<TaxProfileSnapshot>(
                (left, right) => TaxProfileSnapshotConverter.ToJson(left!) == TaxProfileSnapshotConverter.ToJson(right!),
                snapshot => TaxProfileSnapshotConverter.ToJson(snapshot).GetHashCode(),
                snapshot => TaxProfileSnapshotConverter.FromJson(TaxProfileSnapshotConverter.ToJson(snapshot))));

        builder.HasMany(line => line.Taxes).WithOne().HasForeignKey(tax => tax.SaleLineId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(line => line.Taxes).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(line => new { line.SaleId, line.LineNo }).IsUnique();
        builder.HasIndex(line => line.VariantId);
    }
}

/// <summary>EF Core mapping of sale line tax.</summary>
internal sealed class SaleLineTaxConfiguration : IEntityTypeConfiguration<SaleLineTax>
{
    public void Configure(EntityTypeBuilder<SaleLineTax> builder)
    {
        builder.ToTable("sale_line_taxes");
        builder.HasKey(tax => tax.Id);
        builder.Property(tax => tax.Id).ValueGeneratedNever();
        builder.Property(tax => tax.Name).IsRequired().HasMaxLength(120);
        builder.Property(tax => tax.Type).HasUpperSnakeConversion(20);
        builder.Property(tax => tax.Rate).HasColumnType("numeric(19,6)");
        builder.Property(tax => tax.FiscalCode).HasMaxLength(20);
        builder.Property(tax => tax.Base).HasColumnType("numeric(19,4)");
        builder.Property(tax => tax.Amount).HasColumnType("numeric(19,4)");
        builder.HasIndex(tax => tax.SaleLineId);
    }
}

/// <summary>EF Core mapping of discount reason.</summary>
internal sealed class DiscountReasonConfiguration : IEntityTypeConfiguration<DiscountReasonRow>
{
    public void Configure(EntityTypeBuilder<DiscountReasonRow> builder)
    {
        builder.ToTable("discount_reasons");
        builder.HasKey(reason => reason.Code);
        builder.Property(reason => reason.Code).HasMaxLength(40);
        builder.Property(reason => reason.Name).IsRequired().HasMaxLength(120);
        builder.Property(reason => reason.Status).IsRequired().HasMaxLength(20);
    }
}
