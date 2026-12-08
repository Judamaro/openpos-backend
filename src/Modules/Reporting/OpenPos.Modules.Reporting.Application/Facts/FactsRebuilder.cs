// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Facts;

/// <summary>
/// Rebuilds the daily facts of a range of business days from <see cref="ISalesFactsSource"/>, compares them with what is stored and optionally repairs
/// the difference (REP, section 10: the nightly rebuild/verification job). The recomputation goes through <see cref="SaleFactProjector"/>, exactly like
/// the incremental consumers.
/// </summary>
/// <param name="source">The sales source.</param>
/// <param name="store">The facts store.</param>
/// <param name="settings">The business settings (time zone).</param>
/// <param name="catalog">The catalog (category of each variant).</param>
public sealed class FactsRebuilder(ISalesFactsSource source, IFactsStore store, IBusinessSettingsReader settings, ICatalogReader catalog)
{
    /// <summary>Recomputes the facts of the days <paramref name="from"/> to <paramref name="to"/> and compares them with the stored ones.</summary>
    /// <param name="from">First business day.</param>
    /// <param name="to">Last business day.</param>
    /// <param name="repair">Whether to replace the stored rows with the recomputed ones when they differ.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The outcome, or a failure when the business is not set up.</returns>
    public async Task<Result<FactsVerification>> VerifyAsync(DateOnly from, DateOnly to, bool repair, CancellationToken cancellationToken = default)
    {
        var business = await settings.GetAsync(cancellationToken);
        if (business is null)
        {
            return ReportingErrors.SetupRequired();
        }

        // A repair reads and replaces under the lock of its days: a late sale projected in between would be written and then deleted by the replacement.
        // The caller's transaction holds the locks until it commits.
        if (repair)
        {
            await store.LockRangeAsync(from, to, cancellationToken);
        }

        var calendar = BusinessCalendar.For(business.Timezone);
        var fromUtc = calendar.StartOf(from);
        var toUtc = calendar.StartOf(to.AddDays(1));

        var records = new List<SaleFactRecord>();
        var voidedSeen = new HashSet<Guid>();
        await foreach (var sale in source.StreamCompletedAsync(fromUtc, toUtc, null, cancellationToken))
        {
            records.Add(sale);
        }

        var voidedInRange = new List<SaleFactRecord>();
        await foreach (var sale in source.StreamVoidedAsync(fromUtc, toUtc, null, cancellationToken))
        {
            voidedInRange.Add(sale);
        }

        var variantIds = records.Concat(voidedInRange).SelectMany(sale => sale.Lines.Select(line => line.VariantId)).Distinct().ToArray();
        var variants = await catalog.GetVariantsAsync(variantIds, cancellationToken);
        var categoryOf = variants.ToDictionary(pair => pair.Key, pair => pair.Value.CategoryId);

        var expectedSales = new Dictionary<string, SalesDailyFact>();
        var expectedPayments = new Dictionary<string, PaymentDailyFact>();
        var expectedSaleVoids = new Dictionary<string, SalesVoidFact>();
        var expectedPaymentVoids = new Dictionary<string, PaymentVoidFact>();

        foreach (var sale in records)
        {
            var facts = SaleFactProjector.Project(sale, calendar, categoryOf);
            Accumulate(expectedSales, facts.Sales, row => row.Key(), row => row.Add);
            Accumulate(expectedPayments, facts.Payments, row => row.Key(), row => row.Add);
            if (sale.VoidedAt is { } voidedAt && voidedSeen.Add(sale.SaleId))
            {
                AddVoid(facts, calendar.DayOf(voidedAt), expectedSaleVoids, expectedPaymentVoids);
            }
        }

        foreach (var sale in voidedInRange.Where(candidate => voidedSeen.Add(candidate.SaleId)))
        {
            var facts = SaleFactProjector.Project(sale, calendar, categoryOf);
            AddVoid(facts, calendar.DayOf(sale.VoidedAt!.Value), expectedSaleVoids, expectedPaymentVoids);
        }

        var stored = await store.LoadAsync(from, to, cancellationToken);
        var mismatches = 0;
        var rows = 0;
        mismatches += Compare(stored.Sales, expectedSales, row => row.Key(), (left, right) => left.SameFigures(right), ref rows);
        mismatches += Compare(stored.Payments, expectedPayments, row => row.Key(), (left, right) => left.SameFigures(right), ref rows);
        mismatches += Compare(stored.SalesVoids, expectedSaleVoids, row => row.Key(), (left, right) => left.SameFigures(right), ref rows);
        mismatches += Compare(stored.PaymentVoids, expectedPaymentVoids, row => row.Key(), (left, right) => left.SameFigures(right), ref rows);

        var repaired = false;
        if (mismatches > 0 && repair)
        {
            await store.ReplaceAsync(
                from,
                to,
                new FactSnapshot([.. expectedSales.Values], [.. expectedSaleVoids.Values], [.. expectedPayments.Values], [.. expectedPaymentVoids.Values]),
                [
                    .. records.Select(sale => new FactProjection(sale.SaleId, FactProjectionKind.Completed)),
                    .. voidedSeen.Select(saleId => new FactProjection(saleId, FactProjectionKind.Voided)),
                ],
                cancellationToken);
            repaired = true;
        }

        return new FactsVerification(from, to, records.Select(sale => sale.SaleId).Concat(voidedInRange.Select(sale => sale.SaleId)).Distinct().Count(), rows, mismatches, repaired);
    }

    private static void AddVoid(FactSet facts, DateOnly voidDate, Dictionary<string, SalesVoidFact> sales, Dictionary<string, PaymentVoidFact> payments)
    {
        var (saleRows, paymentRows) = SaleFactProjector.ToVoid(facts, voidDate);
        Accumulate(sales, saleRows, row => row.Key(), row => row.Add);
        Accumulate(payments, paymentRows, row => row.Key(), row => row.Add);
    }

    private static void Accumulate<T>(Dictionary<string, T> target, IEnumerable<T> rows, Func<T, string> key, Func<T, Action<T>> adder)
    {
        foreach (var row in rows)
        {
            if (target.TryGetValue(key(row), out var existing))
            {
                adder(existing)(row);
            }
            else
            {
                target[key(row)] = row;
            }
        }
    }

    private static int Compare<T>(IReadOnlyList<T> stored, Dictionary<string, T> expected, Func<T, string> key, Func<T, T, bool> same, ref int rows)
    {
        var storedByKey = stored.ToDictionary(key);
        var differences = 0;
        foreach (var name in storedByKey.Keys.Concat(expected.Keys).Distinct())
        {
            rows++;
            if (!storedByKey.TryGetValue(name, out var left) || !expected.TryGetValue(name, out var right) || !same(left, right))
            {
                differences++;
            }
        }

        return differences;
    }
}
