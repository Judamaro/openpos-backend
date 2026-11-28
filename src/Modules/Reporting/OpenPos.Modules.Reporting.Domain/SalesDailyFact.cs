// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Domain;

/// <summary>
/// One row of <c>sales_daily_facts</c> (REP-01): what a variant sold on a business-time-zone day at a register by a cashier, voided sales excluded
/// (they are subtracted through <see cref="SalesVoidFact"/>). The three counters make <c>sales_count</c> exact for any grouping: <see cref="SalesCount"/>
/// is 1 on one row per sale (ticket-level groupings), <see cref="CategorySalesCount"/> on one row per sale and category, <see cref="VariantSalesCount"/>
/// on every row.
/// </summary>
public sealed class SalesDailyFact
{
    /// <summary>Gets or sets the day in the business time zone.</summary>
    public DateOnly Date { get; set; }

    /// <summary>Gets or sets the branch.</summary>
    public Guid BranchId { get; set; }

    /// <summary>Gets or sets the register.</summary>
    public Guid RegisterId { get; set; }

    /// <summary>Gets or sets the cashier.</summary>
    public Guid CashierId { get; set; }

    /// <summary>Gets or sets the variant.</summary>
    public Guid VariantId { get; set; }

    /// <summary>Gets or sets the category of the variant when it was sold (<see cref="FactKeys.NoCategory"/> when none).</summary>
    public Guid CategoryId { get; set; }

    /// <summary>Gets or sets the units sold.</summary>
    public decimal Units { get; set; }

    /// <summary>Gets or sets quantity times price.</summary>
    public decimal Gross { get; set; }

    /// <summary>Gets or sets line discounts plus the share of the document discount.</summary>
    public decimal Discounts { get; set; }

    /// <summary>Gets or sets the base after discounts.</summary>
    public decimal Net { get; set; }

    /// <summary>Gets or sets the taxes.</summary>
    public decimal Tax { get; set; }

    /// <summary>Gets or sets net plus taxes.</summary>
    public decimal Total { get; set; }

    /// <summary>Gets or sets the cost of the units (average cost snapshot times quantity).</summary>
    public decimal Cost { get; set; }

    /// <summary>Gets or sets the ticket counter.</summary>
    public int SalesCount { get; set; }

    /// <summary>Gets or sets the per-category ticket counter.</summary>
    public int CategorySalesCount { get; set; }

    /// <summary>Gets or sets the per-variant ticket counter.</summary>
    public int VariantSalesCount { get; set; }

    /// <summary>The identity of the row (the primary key).</summary>
    /// <returns>A string that is equal for rows of the same key.</returns>
    public string Key() => $"{Date:yyyy-MM-dd}|{BranchId}|{RegisterId}|{CashierId}|{VariantId}";

    /// <summary>Tells whether every figure equals the figures of another row.</summary>
    /// <param name="other">The other row.</param>
    /// <returns>True when the metrics and the category are equal.</returns>
    public bool SameFigures(SalesDailyFact other) =>
        CategoryId == other.CategoryId && Units == other.Units && Gross == other.Gross && Discounts == other.Discounts && Net == other.Net && Tax == other.Tax
        && Total == other.Total && Cost == other.Cost && SalesCount == other.SalesCount && CategorySalesCount == other.CategorySalesCount && VariantSalesCount == other.VariantSalesCount;

    /// <summary>Adds the figures of another row (same key) to this one.</summary>
    /// <param name="other">The row to add.</param>
    public void Add(SalesDailyFact other)
    {
        Units += other.Units;
        Gross += other.Gross;
        Discounts += other.Discounts;
        Net += other.Net;
        Tax += other.Tax;
        Total += other.Total;
        Cost += other.Cost;
        SalesCount += other.SalesCount;
        CategorySalesCount += other.CategorySalesCount;
        VariantSalesCount += other.VariantSalesCount;
    }
}
