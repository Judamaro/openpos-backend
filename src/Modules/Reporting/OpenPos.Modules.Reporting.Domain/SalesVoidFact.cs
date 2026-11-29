// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Domain;

/// <summary>
/// One row of <c>sales_void_facts</c>: the figures of a voided sale, positive, keyed by the day of the sale and the day of the void. With
/// <c>basis=sale_date</c> the report subtracts it on <see cref="SaleDate"/>, with <c>basis=accounting_date</c> on <see cref="VoidDate"/> (REP-01 RN-4).
/// </summary>
public sealed class SalesVoidFact
{
    /// <summary>Gets or sets the day of the sale in the business time zone.</summary>
    public DateOnly SaleDate { get; set; }

    /// <summary>Gets or sets the day of the void in the business time zone.</summary>
    public DateOnly VoidDate { get; set; }

    /// <summary>Gets or sets the branch.</summary>
    public Guid BranchId { get; set; }

    /// <summary>Gets or sets the register.</summary>
    public Guid RegisterId { get; set; }

    /// <summary>Gets or sets the cashier of the sale.</summary>
    public Guid CashierId { get; set; }

    /// <summary>Gets or sets the variant.</summary>
    public Guid VariantId { get; set; }

    /// <summary>Gets or sets the category.</summary>
    public Guid CategoryId { get; set; }

    /// <summary>Gets or sets the units voided.</summary>
    public decimal Units { get; set; }

    /// <summary>Gets or sets the gross voided.</summary>
    public decimal Gross { get; set; }

    /// <summary>Gets or sets the discounts voided.</summary>
    public decimal Discounts { get; set; }

    /// <summary>Gets or sets the net voided.</summary>
    public decimal Net { get; set; }

    /// <summary>Gets or sets the taxes voided.</summary>
    public decimal Tax { get; set; }

    /// <summary>Gets or sets the total voided.</summary>
    public decimal Total { get; set; }

    /// <summary>Gets or sets the cost voided.</summary>
    public decimal Cost { get; set; }

    /// <summary>Gets or sets the ticket counter.</summary>
    public int SalesCount { get; set; }

    /// <summary>Gets or sets the per-category ticket counter.</summary>
    public int CategorySalesCount { get; set; }

    /// <summary>Gets or sets the per-variant ticket counter.</summary>
    public int VariantSalesCount { get; set; }

    /// <summary>Builds the void row of a sales row.</summary>
    /// <param name="sale">The row of the completed sale.</param>
    /// <param name="voidDate">The day of the void.</param>
    /// <returns>The void row.</returns>
    public static SalesVoidFact From(SalesDailyFact sale, DateOnly voidDate) => new()
    {
        SaleDate = sale.Date,
        VoidDate = voidDate,
        BranchId = sale.BranchId,
        RegisterId = sale.RegisterId,
        CashierId = sale.CashierId,
        VariantId = sale.VariantId,
        CategoryId = sale.CategoryId,
        Units = sale.Units,
        Gross = sale.Gross,
        Discounts = sale.Discounts,
        Net = sale.Net,
        Tax = sale.Tax,
        Total = sale.Total,
        Cost = sale.Cost,
        SalesCount = sale.SalesCount,
        CategorySalesCount = sale.CategorySalesCount,
        VariantSalesCount = sale.VariantSalesCount,
    };

    /// <summary>The identity of the row (the primary key).</summary>
    /// <returns>A string that is equal for rows of the same key.</returns>
    public string Key() => $"{SaleDate:yyyy-MM-dd}|{VoidDate:yyyy-MM-dd}|{BranchId}|{RegisterId}|{CashierId}|{VariantId}";

    /// <summary>Tells whether every figure equals the figures of another row.</summary>
    /// <param name="other">The other row.</param>
    /// <returns>True when the metrics and the category are equal.</returns>
    public bool SameFigures(SalesVoidFact other) =>
        CategoryId == other.CategoryId && Units == other.Units && Gross == other.Gross && Discounts == other.Discounts && Net == other.Net && Tax == other.Tax
        && Total == other.Total && Cost == other.Cost && SalesCount == other.SalesCount && CategorySalesCount == other.CategorySalesCount && VariantSalesCount == other.VariantSalesCount;

    /// <summary>Adds the figures of another row (same key) to this one.</summary>
    /// <param name="other">The row to add.</param>
    public void Add(SalesVoidFact other)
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
