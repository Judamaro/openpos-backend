// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Dashboard;

/// <summary>
/// Handler of GET /dashboard (REP-03). <b>Today is read live from Sales</b> through <see cref="ISalesFactsSource"/> (up to the last minute, whatever the
/// worker has already projected), earlier days come from the facts tables. The result is cached 60 seconds per branch scope, period and permission set.
/// </summary>
/// <param name="queries">The facts queries.</param>
/// <param name="source">The live source of today's sales.</param>
/// <param name="settings">The business settings.</param>
/// <param name="branchScope">The branch scope of the caller.</param>
/// <param name="branches">The branch directory.</param>
/// <param name="users">The user directory.</param>
/// <param name="catalog">The catalog.</param>
/// <param name="cash">The Cash dashboard contract.</param>
/// <param name="stock">The Inventory alerts contract.</param>
/// <param name="permissions">The permissions of the caller.</param>
/// <param name="actor">The caller.</param>
/// <param name="cache">The 60-second cache.</param>
/// <param name="clock">The clock.</param>
/// <param name="backups">The backup status of the installation.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="syncConflicts">The figures of the sync conflict inbox.</param>
/// <param name="incompleteData">Finds the terminals with offline operations still pending (OFF-04 RN-4).</param>
internal sealed class DashboardHandler(
    IReportQueries queries,
    ISalesFactsSource source,
    IBusinessSettingsReader settings,
    IBranchScopeResolver branchScope,
    IBranchDirectory branches,
    IUserDirectory users,
    ICatalogReader catalog,
    ICashDashboardQuery cash,
    IStockAlertQuery stock,
    IPermissionEvaluator permissions,
    ICurrentActor actor,
    DashboardCache cache,
    IClock clock,
    IBackupHealthReader backups,
    IAuditLog audit,
    ISyncConflictStats syncConflicts,
    IncompleteDataService incompleteData) : IQueryHandler<DashboardQuery, DashboardDto>
{
    private static readonly string[] Metrics = ["sales_count", "units", "net", "total", "cost"];

    /// <inheritdoc />
    public async Task<Result<DashboardDto>> Handle(DashboardQuery query, CancellationToken cancellationToken)
    {
        var period = (query.Period ?? "today").ToLowerInvariant();
        if (period is not ("today" or "7d" or "30d" or "mtd"))
        {
            return ReportingErrors.InvalidPeriod();
        }

        var business = await settings.GetAsync(cancellationToken);
        if (business is null)
        {
            return ReportingErrors.SetupRequired();
        }

        Result<IReadOnlyList<Guid>> asked = BranchSelection.Parse(query.BranchIds);
        if (asked.IsFailure)
        {
            return asked.Error;
        }

        var scope = await branchScope.ResolveAsync(actor.UserId ?? Guid.Empty, PermissionCodes.ReportsDashboardRead, cancellationToken);
        Result<BranchSelection> selection = BranchSelection.Resolve(asked.Value, scope, PermissionCodes.ReportsDashboardRead);
        if (selection.IsFailure)
        {
            return selection.Error;
        }

        var branchIds = selection.Value.BranchIds;
        var branchFilter = selection.Value.Requested is { Count: 1 } single ? single[0] : (Guid?)null;

        var scopeIds = branchIds ?? [.. (await branches.ListAsync(cancellationToken)).Select(branch => branch.Id)];
        var withMargin = permissions.Has(PermissionCodes.ReportsMarginRead);
        var key = string.Join('|', period, string.Join(',', scopeIds.Order()), branchFilter?.ToString() ?? "-", PermissionSetKey(actor.Permissions), withMargin);
        return await cache.GetOrCreateAsync(key, async () =>
        {
            var built = await BuildAsync(period, branchFilter, branchIds, withMargin, business, cancellationToken);
            if (withMargin)
            {
                // The margin is a sensitive figure (Annex A): whoever gets it fresh is on the audit trail.
                await audit.RecordAsync(new AuditEntry("reports.margin.read", "dashboard", period, After: new { period, branch_id = branchFilter, branch_ids = branchIds }), cancellationToken);
            }

            return built;
        });
    }

    private static string PermissionSetKey(IReadOnlySet<string> permissionSet) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join(',', permissionSet.Order()))))[..16];

    private async Task<DashboardDto> BuildAsync(string period, Guid? branchFilter, IReadOnlyList<Guid>? branchIds, bool withMargin, BusinessSettingsSnapshot business, CancellationToken cancellationToken)
    {
        var calendar = BusinessCalendar.For(business.Timezone);
        var now = clock.UtcNow;
        var today = calendar.DayOf(now);
        var from = period switch
        {
            "7d" => today.AddDays(-6),
            "30d" => today.AddDays(-29),
            "mtd" => new DateOnly(today.Year, today.Month, 1),
            _ => today,
        };
        var compareFrom = from.AddDays(-7);
        var compareTo = today.AddDays(-7);

        // Earlier days of the period: facts. Today: live.
        var past = new Totals();
        var products = new Dictionary<Guid, ProductAcc>();
        var payments = new Dictionary<Guid, PaymentAcc>();
        if (from < today)
        {
            var pastTo = today.AddDays(-1);
            var totalRow = (await queries.AggregateAsync(Spec(ReportKind.Sales, from, pastTo, [], Metrics, branchIds), false, cancellationToken)).FirstOrDefault();
            past = Totals.From(totalRow);
            foreach (var row in await queries.AggregateAsync(Spec(ReportKind.Sales, from, pastTo, ["variant"], ["units", "net"], branchIds), true, cancellationToken))
            {
                products[Guid.Parse(row.Dimensions["variant"])] = new ProductAcc(null, row.Metrics["units"], row.Metrics["net"]);
            }

            foreach (var row in await queries.AggregateAsync(Spec(ReportKind.Payments, from, pastTo, ["method"], ["amount", "count"], branchIds), true, cancellationToken))
            {
                payments[Guid.Parse(row.Dimensions["method"])] = new PaymentAcc(row.MethodName ?? string.Empty, row.Metrics["amount"], (int)row.Metrics["count"]);
            }
        }

        var live = new Totals();
        var hours = new SortedDictionary<int, (int Count, decimal Net)>();
        await foreach (var sale in source.StreamCompletedAsync(calendar.StartOf(today), calendar.StartOf(today.AddDays(1)), branchIds, cancellationToken))
        {
            if (sale.VoidedAt is not null)
            {
                continue;
            }

            var net = sale.Lines.Sum(line => line.NetAmount);
            live = live.Plus(1, sale.Lines.Sum(line => line.Quantity), net, sale.Lines.Sum(line => line.Total), sale.Lines.Sum(line => decimal.Round((line.UnitCost ?? 0m) * line.Quantity, 4, MidpointRounding.AwayFromZero)));
            var hour = calendar.HourOf(sale.SaleAt);
            var current = hours.GetValueOrDefault(hour);
            hours[hour] = (current.Count + 1, current.Net + net);
            foreach (var line in sale.Lines)
            {
                var existing = products.GetValueOrDefault(line.VariantId);
                products[line.VariantId] = new ProductAcc(line.Name, (existing?.Units ?? 0m) + line.Quantity, (existing?.Net ?? 0m) + line.NetAmount);
            }

            foreach (var payment in sale.Payments.Where(item => item.Status is "CAPTURED" or "REFUNDED"))
            {
                var existing = payments.GetValueOrDefault(payment.MethodId);
                payments[payment.MethodId] = new PaymentAcc(payment.MethodName, (existing?.Amount ?? 0m) + payment.Amount, (existing?.Count ?? 0) + 1);
            }
        }

        var all = past.Plus(live);
        var compare = Totals.From((await queries.AggregateAsync(Spec(ReportKind.Sales, compareFrom, compareTo, [], Metrics, branchIds), false, cancellationToken)).FirstOrDefault());

        var topProducts = products.OrderByDescending(pair => pair.Value.Net).ThenByDescending(pair => pair.Value.Units).Take(10).ToList();
        var unnamed = topProducts.Where(pair => pair.Value.Name is null).Select(pair => pair.Key).ToArray();
        var variants = unnamed.Length == 0 ? new Dictionary<Guid, SellableVariant>() : (await catalog.GetVariantsAsync(unnamed, cancellationToken)).ToDictionary(pair => pair.Key, pair => pair.Value);

        var collected = payments.Values.Sum(item => item.Amount);
        var mix = payments
            .OrderByDescending(pair => pair.Value.Amount)
            .Select(pair => new DashboardPaymentMixDto(
                pair.Key,
                pair.Value.Name,
                pair.Value.Amount,
                pair.Value.Count,
                Percent(pair.Value.Amount, collected) ?? "0.00"))
            .ToList();

        var open = await cash.GetOpenRegistersAsync(branchIds, cancellationToken);
        var cashierNames = await users.GetManyAsync(open.Select(item => item.OpenedBy), cancellationToken);
        var openItems = new List<DashboardOpenRegisterDto>();
        foreach (var item in open)
        {
            var register = await branches.GetRegisterAsync(item.RegisterId, cancellationToken);
            openItems.Add(new DashboardOpenRegisterDto(item.RegisterId, register?.Name, item.BranchId, item.OpenedBy, cashierNames.GetValueOrDefault(item.OpenedBy)?.FullName, item.OpenedAt, item.Status));
        }

        var weekStart = BusinessCalendar.WeekStart(today);
        var differences = await cash.GetDifferencesAsync(calendar.StartOf(weekStart), now.AddMinutes(1), branchIds, cancellationToken);
        var alerts = await stock.CountActiveAsync(branchIds, cancellationToken);
        var backupHealth = await backups.GetAsync(cancellationToken);
        var overdueConflicts = await syncConflicts.CountOverdueAsync(now, cancellationToken);

        var incomplete = await incompleteData.FindAsync(branchIds, calendar.StartOf(today.AddDays(1)), cancellationToken);
        return new DashboardDto(
            business.BaseCurrency,
            period,
            from,
            today,
            branchFilter,
            new DashboardKpisDto(all.Net, all.Sales, all.Sales == 0 ? 0m : decimal.Round(all.Total / all.Sales, 4, MidpointRounding.AwayFromZero), all.Units),
            new DashboardComparisonDto(compareFrom, compareTo, compare.Net, Percent(all.Net - compare.Net, compare.Net)),
            [.. hours.Select(pair => new DashboardHourDto(pair.Key, pair.Value.Count, pair.Value.Net))],
            [.. topProducts.Select(pair => new DashboardProductDto(pair.Key, pair.Value.Name ?? variants.GetValueOrDefault(pair.Key)?.DisplayName, pair.Value.Units, pair.Value.Net))],
            mix,
            new DashboardOpenRegistersDto(openItems.Count, openItems),
            alerts,
            new DashboardCashDifferencesDto(weekStart, differences.Sessions, differences.SurplusTotal, differences.ShortageTotal, differences.Net, differences.OutOfToleranceSessions),
            withMargin ? new DashboardMarginDto(all.Cost, all.Net - all.Cost, Percent(all.Net - all.Cost, all.Net)) : null,
            backupHealth.Overdue,
            backupHealth.LastSuccessfulAt,
            overdueConflicts,
            now,
            incomplete);
    }

    private static ReportParameters Spec(ReportKind kind, DateOnly from, DateOnly to, IReadOnlyList<string> dimensions, IReadOnlyList<string> metrics, IReadOnlyList<Guid>? branchIds) =>
        new(kind, from, to, dimensions, metrics, branchIds, SalesBasis.SaleDate, string.Empty, null);

    private static string? Percent(decimal part, decimal whole) =>
        whole == 0m ? null : decimal.Round(part * 100m / whole, 2, MidpointRounding.AwayFromZero).ToString("F2", CultureInfo.InvariantCulture);

    private sealed record ProductAcc(string? Name, decimal Units, decimal Net);

    private sealed record PaymentAcc(string Name, decimal Amount, int Count);

    private sealed record Totals(int Sales = 0, decimal Units = 0m, decimal Net = 0m, decimal Total = 0m, decimal Cost = 0m)
    {
        public static Totals From(ReportRow? row) =>
            row is null
                ? new Totals()
                : new Totals((int)row.Metrics.GetValueOrDefault("sales_count"), row.Metrics.GetValueOrDefault("units"), row.Metrics.GetValueOrDefault("net"), row.Metrics.GetValueOrDefault("total"), row.Metrics.GetValueOrDefault("cost"));

        public Totals Plus(int sales, decimal units, decimal net, decimal total, decimal cost) => new(Sales + sales, Units + units, Net + net, Total + total, Cost + cost);

        public Totals Plus(Totals other) => Plus(other.Sales, other.Units, other.Net, other.Total, other.Cost);
    }
}
