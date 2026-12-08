// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Infrastructure.Services;

/// <summary>
/// Dapper implementation of <see cref="IFactsStore"/>. Writes are upserts that add to the existing figures, so concurrent deliveries of different
/// sales to the same day cannot lose an update. Reads go through the module DbContext.
/// </summary>
/// <param name="session">The database session (the transaction of the outbox delivery or of the job).</param>
/// <param name="context">The module DbContext (reads).</param>
internal sealed class FactsStore(IDbSession session, ReportingDbContext context) : IFactsStore
{
    private const string UpsertSales =
        """
        INSERT INTO reporting.sales_daily_facts AS f
            (date, branch_id, register_id, cashier_id, variant_id, category_id, units, gross, discounts, net, tax, total, cost, sales_count, category_sales_count, variant_sales_count)
        VALUES (@Date, @BranchId, @RegisterId, @CashierId, @VariantId, @CategoryId, @Units, @Gross, @Discounts, @Net, @Tax, @Total, @Cost, @SalesCount, @CategorySalesCount, @VariantSalesCount)
        ON CONFLICT (date, branch_id, register_id, cashier_id, variant_id) DO UPDATE
           SET category_id = EXCLUDED.category_id, units = f.units + EXCLUDED.units, gross = f.gross + EXCLUDED.gross, discounts = f.discounts + EXCLUDED.discounts,
               net = f.net + EXCLUDED.net, tax = f.tax + EXCLUDED.tax, total = f.total + EXCLUDED.total, cost = f.cost + EXCLUDED.cost,
               sales_count = f.sales_count + EXCLUDED.sales_count, category_sales_count = f.category_sales_count + EXCLUDED.category_sales_count,
               variant_sales_count = f.variant_sales_count + EXCLUDED.variant_sales_count
        """;

    private const string UpsertSalesVoid =
        """
        INSERT INTO reporting.sales_void_facts AS f
            (sale_date, void_date, branch_id, register_id, cashier_id, variant_id, category_id, units, gross, discounts, net, tax, total, cost, sales_count, category_sales_count, variant_sales_count)
        VALUES (@SaleDate, @VoidDate, @BranchId, @RegisterId, @CashierId, @VariantId, @CategoryId, @Units, @Gross, @Discounts, @Net, @Tax, @Total, @Cost, @SalesCount, @CategorySalesCount, @VariantSalesCount)
        ON CONFLICT (sale_date, void_date, branch_id, register_id, cashier_id, variant_id) DO UPDATE
           SET category_id = EXCLUDED.category_id, units = f.units + EXCLUDED.units, gross = f.gross + EXCLUDED.gross, discounts = f.discounts + EXCLUDED.discounts,
               net = f.net + EXCLUDED.net, tax = f.tax + EXCLUDED.tax, total = f.total + EXCLUDED.total, cost = f.cost + EXCLUDED.cost,
               sales_count = f.sales_count + EXCLUDED.sales_count, category_sales_count = f.category_sales_count + EXCLUDED.category_sales_count,
               variant_sales_count = f.variant_sales_count + EXCLUDED.variant_sales_count
        """;

    private const string UpsertPayments =
        """
        INSERT INTO reporting.payments_daily_facts AS f (date, branch_id, register_id, cashier_id, method_id, method_name, amount, payment_count)
        VALUES (@Date, @BranchId, @RegisterId, @CashierId, @MethodId, @MethodName, @Amount, @Count)
        ON CONFLICT (date, branch_id, register_id, cashier_id, method_id) DO UPDATE
           SET method_name = EXCLUDED.method_name, amount = f.amount + EXCLUDED.amount, payment_count = f.payment_count + EXCLUDED.payment_count
        """;

    private const string UpsertPaymentsVoid =
        """
        INSERT INTO reporting.payments_void_facts AS f (sale_date, void_date, branch_id, register_id, cashier_id, method_id, method_name, amount, payment_count)
        VALUES (@SaleDate, @VoidDate, @BranchId, @RegisterId, @CashierId, @MethodId, @MethodName, @Amount, @Count)
        ON CONFLICT (sale_date, void_date, branch_id, register_id, cashier_id, method_id) DO UPDATE
           SET method_name = EXCLUDED.method_name, amount = f.amount + EXCLUDED.amount, payment_count = f.payment_count + EXCLUDED.payment_count
        """;

    /// <summary>The days a range locks one by one; a longer range takes the lock of all the days instead.</summary>
    private const int MaxDayLocks = 62;

    private const string AllDaysKey = "reporting:facts:all";

    /// <inheritdoc />
    public async Task LockRangeAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        if (to.DayNumber - from.DayNumber + 1 > MaxDayLocks)
        {
            await session.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", new { key = AllDaysKey }, cancellationToken);
            return;
        }

        // The all-days lock is taken shared by every writer, so a long rebuild (exclusive on it) waits for them and holds them back.
        await session.ExecuteAsync("SELECT pg_advisory_xact_lock_shared(hashtextextended(@key, 0))", new { key = AllDaysKey }, cancellationToken);
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            await session.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", new { key = DayKey(day) }, cancellationToken);
        }
    }

    /// <summary>The key of the advisory lock of a business day.</summary>
    /// <param name="day">The day.</param>
    /// <returns>The key.</returns>
    internal static string DayKey(DateOnly day) => $"reporting:facts:{day:yyyy-MM-dd}";

    private async Task LockDaysSharedAsync(IEnumerable<DateOnly> days, CancellationToken cancellationToken)
    {
        var ordered = days.Distinct().Order().ToList();
        if (ordered.Count == 0)
        {
            return;
        }

        await session.ExecuteAsync("SELECT pg_advisory_xact_lock_shared(hashtextextended(@key, 0))", new { key = AllDaysKey }, cancellationToken);
        foreach (var day in ordered)
        {
            await session.ExecuteAsync("SELECT pg_advisory_xact_lock_shared(hashtextextended(@key, 0))", new { key = DayKey(day) }, cancellationToken);
        }
    }

    /// <summary>Claims the record of a sale; false when it exists already. Runs under the day locks of the caller.</summary>
    private async Task<bool> ClaimAsync(FactProjection projection, CancellationToken cancellationToken) =>
        await session.ExecuteAsync(
            "INSERT INTO reporting.fact_projections (sale_id, kind) VALUES (@SaleId, @Kind) ON CONFLICT DO NOTHING",
            new { projection.SaleId, Kind = KindName(projection.Kind) },
            cancellationToken) > 0;

    private static string KindName(FactProjectionKind kind) => kind == FactProjectionKind.Completed ? "COMPLETED" : "VOIDED";

    /// <inheritdoc />
    public async Task<bool> AddSaleAsync(Guid saleId, FactSet facts, CancellationToken cancellationToken)
    {
        await LockDaysSharedAsync(facts.Sales.Select(row => row.Date).Concat(facts.Payments.Select(row => row.Date)), cancellationToken);
        if (!await ClaimAsync(new FactProjection(saleId, FactProjectionKind.Completed), cancellationToken))
        {
            return false;
        }

        await WriteSaleAsync(facts, cancellationToken);
        return true;
    }

    private async Task WriteSaleAsync(FactSet facts, CancellationToken cancellationToken)
    {
        foreach (var row in facts.Sales)
        {
            await session.ExecuteAsync(UpsertSales, Sales(row), cancellationToken);
        }

        foreach (var row in facts.Payments)
        {
            await session.ExecuteAsync(UpsertPayments, Payment(row), cancellationToken);
        }
    }

    /// <inheritdoc />
    public async Task<bool> AddVoidAsync(Guid saleId, IReadOnlyList<SalesVoidFact> sales, IReadOnlyList<PaymentVoidFact> payments, CancellationToken cancellationToken)
    {
        await LockDaysSharedAsync(
            sales.SelectMany(row => new[] { row.SaleDate, row.VoidDate }).Concat(payments.SelectMany(row => new[] { row.SaleDate, row.VoidDate })),
            cancellationToken);
        if (!await ClaimAsync(new FactProjection(saleId, FactProjectionKind.Voided), cancellationToken))
        {
            return false;
        }

        await WriteVoidAsync(sales, payments, cancellationToken);
        return true;
    }

    private async Task WriteVoidAsync(IReadOnlyList<SalesVoidFact> sales, IReadOnlyList<PaymentVoidFact> payments, CancellationToken cancellationToken)
    {
        foreach (var row in sales)
        {
            await session.ExecuteAsync(UpsertSalesVoid, SalesVoid(row), cancellationToken);
        }

        foreach (var row in payments)
        {
            await session.ExecuteAsync(UpsertPaymentsVoid, PaymentVoid(row), cancellationToken);
        }
    }

    /// <inheritdoc />
    public async Task<FactSnapshot> LoadAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        new(
            await context.SalesDailyFacts.AsNoTracking().Where(fact => fact.Date >= from && fact.Date <= to).ToListAsync(cancellationToken),
            await context.SalesVoidFacts.AsNoTracking().Where(fact => (fact.SaleDate >= from && fact.SaleDate <= to) || (fact.VoidDate >= from && fact.VoidDate <= to)).ToListAsync(cancellationToken),
            await context.PaymentDailyFacts.AsNoTracking().Where(fact => fact.Date >= from && fact.Date <= to).ToListAsync(cancellationToken),
            await context.PaymentVoidFacts.AsNoTracking().Where(fact => (fact.SaleDate >= from && fact.SaleDate <= to) || (fact.VoidDate >= from && fact.VoidDate <= to)).ToListAsync(cancellationToken));

    /// <inheritdoc />
    public async Task ReplaceAsync(DateOnly from, DateOnly to, FactSnapshot snapshot, IReadOnlyList<FactProjection> projections, CancellationToken cancellationToken)
    {
        var range = new { from = Date(from), to = Date(to) };
        await session.ExecuteAsync("DELETE FROM reporting.sales_daily_facts WHERE date >= @from AND date <= @to", range, cancellationToken);
        await session.ExecuteAsync("DELETE FROM reporting.payments_daily_facts WHERE date >= @from AND date <= @to", range, cancellationToken);
        await session.ExecuteAsync("DELETE FROM reporting.sales_void_facts WHERE (sale_date >= @from AND sale_date <= @to) OR (void_date >= @from AND void_date <= @to)", range, cancellationToken);
        await session.ExecuteAsync("DELETE FROM reporting.payments_void_facts WHERE (sale_date >= @from AND sale_date <= @to) OR (void_date >= @from AND void_date <= @to)", range, cancellationToken);
        await LockDaysSharedAsync(snapshot.Sales.Select(row => row.Date).Concat(snapshot.Payments.Select(row => row.Date)), cancellationToken);
        await WriteSaleAsync(new FactSet(snapshot.Sales, snapshot.Payments), cancellationToken);
        await LockDaysSharedAsync(
            snapshot.SalesVoids.SelectMany(row => new[] { row.SaleDate, row.VoidDate }).Concat(snapshot.PaymentVoids.SelectMany(row => new[] { row.SaleDate, row.VoidDate })),
            cancellationToken);
        await WriteVoidAsync(snapshot.SalesVoids, snapshot.PaymentVoids, cancellationToken);

        // The records of everything the rebuild accounts for: an event of these sales that is consumed later finds its record and writes nothing.
        foreach (var projection in projections)
        {
            await session.ExecuteAsync(
                "INSERT INTO reporting.fact_projections (sale_id, kind) VALUES (@SaleId, @Kind) ON CONFLICT DO NOTHING",
                new { projection.SaleId, Kind = KindName(projection.Kind) },
                cancellationToken);
        }
    }

    private static DateTime Date(DateOnly date) => date.ToDateTime(TimeOnly.MinValue);

    private static object Sales(SalesDailyFact row) => new
    {
        Date = Date(row.Date), row.BranchId, row.RegisterId, row.CashierId, row.VariantId, row.CategoryId, row.Units, row.Gross, row.Discounts, row.Net, row.Tax, row.Total, row.Cost,
        row.SalesCount, row.CategorySalesCount, row.VariantSalesCount,
    };

    private static object SalesVoid(SalesVoidFact row) => new
    {
        SaleDate = Date(row.SaleDate), VoidDate = Date(row.VoidDate), row.BranchId, row.RegisterId, row.CashierId, row.VariantId, row.CategoryId, row.Units, row.Gross, row.Discounts, row.Net,
        row.Tax, row.Total, row.Cost, row.SalesCount, row.CategorySalesCount, row.VariantSalesCount,
    };

    private static object Payment(PaymentDailyFact row) => new
    {
        Date = Date(row.Date), row.BranchId, row.RegisterId, row.CashierId, row.MethodId, row.MethodName, row.Amount, row.Count,
    };

    private static object PaymentVoid(PaymentVoidFact row) => new
    {
        SaleDate = Date(row.SaleDate), VoidDate = Date(row.VoidDate), row.BranchId, row.RegisterId, row.CashierId, row.MethodId, row.MethodName, row.Amount, row.Count,
    };
}
