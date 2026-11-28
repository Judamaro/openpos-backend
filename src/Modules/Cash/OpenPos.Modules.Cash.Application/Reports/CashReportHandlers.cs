// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Application.Reports;

/// <summary>A CLOSED session as the cash reports read it (Dapper row: positional so the types match the columns).</summary>
public sealed record ClosedSessionRow(
    Guid Id,
    long Number,
    Guid RegisterId,
    Guid BranchId,
    Guid OpenedBy,
    DateTime OpenedAt,
    DateTime? ClosedAt,
    decimal ExpectedCash,
    decimal CountedCash,
    decimal CashDifference,
    decimal ClosingTolerance,
    Guid? ApprovedBy,
    string? ClosingNote);

/// <summary>Filter of the closed-session read: sessions opened in the half-open interval [<c>FromUtc</c>, <c>ToUtc</c>) that match the optional criteria.</summary>
/// <param name="FromUtc">Start of the interval (inclusive).</param>
/// <param name="ToUtc">End of the interval (exclusive).</param>
/// <param name="BranchId">Branch identifier.</param>
/// <param name="RegisterId">Register identifier.</param>
/// <param name="UserId">User (cashier) identifier.</param>
/// <param name="OnlyOutOfTolerance">Restricts the result to sessions out of tolerance.</param>
public sealed record ClosedSessionFilter(DateTimeOffset FromUtc, DateTimeOffset ToUtc, Guid? BranchId, Guid? RegisterId, Guid? UserId, bool OnlyOutOfTolerance);

/// <summary>Output format of the cash reports.</summary>
public enum ReportFormat
{
    /// <summary>JSON body.</summary>
    Json,
    /// <summary>CSV file.</summary>
    Csv,
    /// <summary>PDF file.</summary>
    Pdf,
}

/// <summary>The query string of both CAJ-03 reports.</summary>
public sealed record CashReportFilters(DateOnly? From, DateOnly? To, Guid? BranchId, Guid? RegisterId, Guid? UserId, bool OnlyOutOfTolerance, string? Format);

/// <summary>A report as JSON, or the file it was exported to.</summary>
public sealed record ReportOutput<TBody>(TBody? Body, ExportedFile? File)
    where TBody : class;

/// <summary>One closed session of the cash-differences report (CAJ-03).</summary>
/// <param name="SessionId">Cash session identifier.</param>
/// <param name="Number">Consecutive number of the session in its register.</param>
/// <param name="RegisterId">Register identifier.</param>
/// <param name="RegisterName">Register name.</param>
/// <param name="BranchId">Branch identifier.</param>
/// <param name="BranchName">Branch name.</param>
/// <param name="OpenedBy">User who opened the session.</param>
/// <param name="OpenedByName">Name of the user who opened the session.</param>
/// <param name="OpenedAt">When the session was opened.</param>
/// <param name="ClosedAt">When the session was closed.</param>
/// <param name="ExpectedCash">Cash the system expected in the drawer.</param>
/// <param name="CountedCash">Cash the cashier counted.</param>
/// <param name="CashDifference">Counted cash minus expected cash (negative is a shortage).</param>
/// <param name="Tolerance">Closing tolerance in force for the session.</param>
/// <param name="OutOfTolerance">Whether the difference exceeds the tolerance.</param>
/// <param name="ApprovedBy">Supervisor who approved the difference.</param>
/// <param name="ApprovedByName">Name of the approving supervisor.</param>
/// <param name="Note">Closing note.</param>
/// <param name="SoldByCashier">Sales of the session split by cashier.</param>
public sealed record CashDifferenceRowDto(
    Guid SessionId,
    long Number,
    Guid RegisterId,
    string? RegisterName,
    Guid BranchId,
    string? BranchName,
    Guid OpenedBy,
    string? OpenedByName,
    DateTimeOffset OpenedAt,
    DateTimeOffset? ClosedAt,
    [property: MoneyString] decimal ExpectedCash,
    [property: MoneyString] decimal CountedCash,
    [property: MoneyString] decimal CashDifference,
    [property: MoneyString] decimal Tolerance,
    bool OutOfTolerance,
    Guid? ApprovedBy,
    string? ApprovedByName,
    string? Note,
    IReadOnlyList<ZReportCashier> SoldByCashier);

/// <summary>Totals of the filtered sessions. <c>ShortageTotal</c> is negative (the sum of the negative differences).</summary>
public sealed record CashDifferencesSummary(
    int Sessions,
    [property: MoneyString] decimal SurplusTotal,
    [property: MoneyString] decimal ShortageTotal,
    [property: MoneyString] decimal Net,
    int OutOfToleranceSessions);

/// <summary>The cash-differences report (CAJ-03): one row per closed session, with the totals of the filtered sessions.</summary>
/// <param name="Currency">Currency code of the amounts.</param>
/// <param name="From">First day of the period.</param>
/// <param name="To">Last day of the period.</param>
/// <param name="Data">Report rows.</param>
/// <param name="Summary">Totals of the filtered sessions.</param>
/// <param name="NextCursor">Cursor of the next page, or null on the last page.</param>
public sealed record CashDifferencesReportDto(
    string Currency,
    DateOnly From,
    DateOnly To,
    IReadOnlyList<CashDifferenceRowDto> Data,
    CashDifferencesSummary Summary,
    string? NextCursor);

/// <summary>Cash differences of one cashier over the report period (CAJ-03).</summary>
/// <param name="UserId">User (cashier) identifier.</param>
/// <param name="Name">Name.</param>
/// <param name="Sessions">Number of sessions.</param>
/// <param name="SurplusTotal">Sum of the positive differences.</param>
/// <param name="ShortageTotal">Sum of the negative differences (a negative number).</param>
/// <param name="Net">Net difference (surpluses plus shortages).</param>
/// <param name="OutOfToleranceSessions">Sessions whose difference exceeded the tolerance.</param>
/// <param name="AuthorizedVoids">Sales voids authorized by a supervisor.</param>
public sealed record CashierDifferenceDto(
    Guid UserId,
    string? Name,
    int Sessions,
    [property: MoneyString] decimal SurplusTotal,
    [property: MoneyString] decimal ShortageTotal,
    [property: MoneyString] decimal Net,
    int OutOfToleranceSessions,
    int AuthorizedVoids);

/// <summary>The cash-differences-by-cashier report (CAJ-03): one row per cashier.</summary>
/// <param name="Currency">Currency code of the amounts.</param>
/// <param name="From">First day of the period.</param>
/// <param name="To">Last day of the period.</param>
/// <param name="Data">Report rows.</param>
/// <param name="NextCursor">Cursor of the next page, or null on the last page.</param>
public sealed record CashDifferencesByCashierReportDto(
    string Currency,
    DateOnly From,
    DateOnly To,
    IReadOnlyList<CashierDifferenceDto> Data,
    string? NextCursor);

/// <summary>GET /reports/cash-differences (CAJ-03). Exporting (<c>format=csv|pdf</c>) also needs <c>reports.export</c> and is audited.</summary>
[Audited(PermissionCodes.ReportsExport)]
public sealed record CashDifferencesReportQuery(CashReportFilters Filters) : IQuery<ReportOutput<CashDifferencesReportDto>>;

/// <summary>GET /reports/cash-differences-by-cashier: the differences grouped by cashier.</summary>
/// <param name="Filters">Filters of the report.</param>
[Audited(PermissionCodes.ReportsExport)]
public sealed record CashDifferencesByCashierQuery(CashReportFilters Filters) : IQuery<ReportOutput<CashDifferencesByCashierReportDto>>;

internal sealed record PreparedReport(
    string Currency,
    int MinorUnits,
    DateOnly From,
    DateOnly To,
    ReportFormat Format,
    IReadOnlyList<ClosedSessionRow> Rows,
    IReadOnlyDictionary<Guid, SalesSessionSummary> Sales,
    IReadOnlyDictionary<Guid, UserSummary> Users,
    BusinessSettingsSnapshot Settings);

internal sealed class CashReportHandlers(
    ICashQueries queries,
    IBusinessSettingsReader business,
    IBranchDirectory branches,
    IUserDirectory users,
    ISalesSessionSummaryQuery salesSummary,
    ITabularExporter exporter,
    IPermissionEvaluator permissions,
    ICurrentActor actor,
    IClock clock,
    IAuditLog audit) :
    IQueryHandler<CashDifferencesReportQuery, ReportOutput<CashDifferencesReportDto>>,
    IQueryHandler<CashDifferencesByCashierQuery, ReportOutput<CashDifferencesByCashierReportDto>>
{
    public const int MaxDays = 366;

    public async Task<Result<ReportOutput<CashDifferencesReportDto>>> Handle(CashDifferencesReportQuery query, CancellationToken cancellationToken)
    {
        var prepared = await PrepareAsync(query.Filters, cancellationToken);
        if (prepared.IsFailure)
        {
            return prepared.Error;
        }

        var p = prepared.Value;
        var registers = new Dictionary<Guid, string?>();
        foreach (var id in p.Rows.Select(row => row.RegisterId).Distinct())
        {
            registers[id] = (await branches.GetRegisterAsync(id, cancellationToken))?.Name;
        }

        var branchNames = (await branches.ListAsync(cancellationToken)).ToDictionary(item => item.Id, item => item.Name);
        string? UserName(Guid? id) => id is { } value && p.Users.TryGetValue(value, out var user) ? user.FullName : null;

        var rows = p.Rows.Select(row => new CashDifferenceRowDto(
            row.Id,
            row.Number,
            row.RegisterId,
            registers.GetValueOrDefault(row.RegisterId),
            row.BranchId,
            branchNames.GetValueOrDefault(row.BranchId),
            row.OpenedBy,
            UserName(row.OpenedBy),
            Utc(row.OpenedAt),
            row.ClosedAt is { } closed ? Utc(closed) : null,
            row.ExpectedCash,
            row.CountedCash,
            row.CashDifference,
            row.ClosingTolerance,
            CashDifferencePolicy.IsOutOfTolerance(row.CashDifference, row.ClosingTolerance),
            row.ApprovedBy,
            UserName(row.ApprovedBy),
            row.ClosingNote,
            [.. (p.Sales.TryGetValue(row.Id, out var sales) ? sales.SoldByCashier : []).Select(item => new ZReportCashier(item.CashierId, UserName(item.CashierId), item.SalesCount, item.Amount))])).ToList();

        var summary = new CashDifferencesSummary(
            rows.Count,
            rows.Where(row => row.CashDifference > 0).Sum(row => row.CashDifference),
            rows.Where(row => row.CashDifference < 0).Sum(row => row.CashDifference),
            rows.Sum(row => row.CashDifference),
            rows.Count(row => row.OutOfTolerance));
        var body = new CashDifferencesReportDto(p.Currency, p.From, p.To, rows, summary, null);

        if (p.Format == ReportFormat.Json)
        {
            return new ReportOutput<CashDifferencesReportDto>(body, null);
        }

        var report = new TabularReport(
            "Diferencias de caja",
            $"cash-differences_{p.From:yyyyMMdd}_{p.To:yyyyMMdd}",
            [
                TabularColumn.Integer("Sesión"),
                TabularColumn.Text("Caja"),
                TabularColumn.Text("Sucursal"),
                TabularColumn.Text("Cajero"),
                TabularColumn.DateTimeUtc("Apertura (UTC)"),
                TabularColumn.DateTimeUtc("Cierre (UTC)"),
                TabularColumn.Money("Esperado", p.Currency, p.MinorUnits),
                TabularColumn.Money("Contado", p.Currency, p.MinorUnits),
                TabularColumn.Money("Diferencia", p.Currency, p.MinorUnits),
                TabularColumn.Money("Tolerancia", p.Currency, p.MinorUnits),
                TabularColumn.Flag("Fuera de tolerancia"),
                TabularColumn.Text("Aprobó"),
                TabularColumn.Text("Observación"),
            ],
            [.. rows.Select(row => (IReadOnlyList<object?>)[row.Number, row.RegisterName, row.BranchName, row.OpenedByName, row.OpenedAt, row.ClosedAt, row.ExpectedCash, row.CountedCash, row.CashDifference, row.Tolerance, row.OutOfTolerance, row.ApprovedByName, row.Note])],
            Header(p, query.Filters, "Diferencias de caja"));
        return await ExportAsync<CashDifferencesReportDto>(report, p, "cash-differences", rows.Count, cancellationToken);
    }

    public async Task<Result<ReportOutput<CashDifferencesByCashierReportDto>>> Handle(CashDifferencesByCashierQuery query, CancellationToken cancellationToken)
    {
        var prepared = await PrepareAsync(query.Filters, cancellationToken);
        if (prepared.IsFailure)
        {
            return prepared.Error;
        }

        var p = prepared.Value;
        var rows = p.Rows
            .GroupBy(row => row.OpenedBy)
            .Select(group => new CashierDifferenceDto(
                group.Key,
                p.Users.TryGetValue(group.Key, out var user) ? user.FullName : null,
                group.Count(),
                group.Where(row => row.CashDifference > 0).Sum(row => row.CashDifference),
                group.Where(row => row.CashDifference < 0).Sum(row => row.CashDifference),
                group.Sum(row => row.CashDifference),
                group.Count(row => CashDifferencePolicy.IsOutOfTolerance(row.CashDifference, row.ClosingTolerance)),
                group.Sum(row => p.Sales.TryGetValue(row.Id, out var sales) ? sales.VoidsCount : 0)))
            .OrderBy(item => item.Net)
            .ThenBy(item => item.Name)
            .ToList();
        var body = new CashDifferencesByCashierReportDto(p.Currency, p.From, p.To, rows, null);

        if (p.Format == ReportFormat.Json)
        {
            return new ReportOutput<CashDifferencesByCashierReportDto>(body, null);
        }

        var report = new TabularReport(
            "Diferencias de caja por cajero",
            $"cash-differences-by-cashier_{p.From:yyyyMMdd}_{p.To:yyyyMMdd}",
            [
                TabularColumn.Text("Cajero"),
                TabularColumn.Integer("Sesiones"),
                TabularColumn.Money("Sobrantes", p.Currency, p.MinorUnits),
                TabularColumn.Money("Faltantes", p.Currency, p.MinorUnits),
                TabularColumn.Money("Neto", p.Currency, p.MinorUnits),
                TabularColumn.Integer("Sesiones fuera de tolerancia"),
                TabularColumn.Integer("Anulaciones autorizadas"),
            ],
            [.. rows.Select(row => (IReadOnlyList<object?>)[row.Name, row.Sessions, row.SurplusTotal, row.ShortageTotal, row.Net, row.OutOfToleranceSessions, row.AuthorizedVoids])],
            Header(p, query.Filters, "Diferencias de caja por cajero"));
        return await ExportAsync<CashDifferencesByCashierReportDto>(report, p, "cash-differences-by-cashier", rows.Count, cancellationToken);
    }

    private async Task<Result<ReportOutput<T>>> ExportAsync<T>(TabularReport report, PreparedReport p, string name, int rowCount, CancellationToken cancellationToken)
        where T : class
    {
        // REP-02 RN-4: exporting needs reports.export on top of the permission of the report, and every export is audited.
        var allowed = await permissions.RequireOrOverrideAsync(PermissionCodes.ReportsExport, cancellationToken);
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        var file = p.Format == ReportFormat.Csv ? exporter.ToCsv(report) : exporter.ToPdf(report);
        await audit.RecordAsync(
            new AuditEntry(
                "report.exported",
                "report",
                name,
                After: new { report = name, format = p.Format.ToString().ToUpperInvariant(), from = p.From, to = p.To, rows = rowCount },
                AuthorizedBy: allowed.Value.AuthorizedBy),
            cancellationToken);
        return new ReportOutput<T>(null, file);
    }

    private IReadOnlyList<KeyValuePair<string, string>> Header(PreparedReport p, CashReportFilters filters, string title)
    {
        var header = new List<KeyValuePair<string, string>>
        {
            new("Negocio", p.Settings.TradeName ?? p.Settings.LegalName),
            new("NIT", p.Settings.TaxId),
            new("Rango", $"{p.From:yyyy-MM-dd} a {p.To:yyyy-MM-dd} ({p.Settings.Timezone})"),
        };
        var applied = new List<string>();
        if (filters.BranchId is { } branch)
        {
            applied.Add($"sucursal={branch}");
        }

        if (filters.RegisterId is { } register)
        {
            applied.Add($"caja={register}");
        }

        if (filters.UserId is { } user)
        {
            applied.Add($"cajero={user}");
        }

        if (filters.OnlyOutOfTolerance)
        {
            applied.Add("solo fuera de tolerancia");
        }

        header.Add(new("Filtros", applied.Count == 0 ? "ninguno" : string.Join(", ", applied)));
        header.Add(new("Generado", clock.UtcNow.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture)));
        header.Add(new("Usuario", actor.Username ?? actor.UserId?.ToString() ?? string.Empty));
        _ = title;
        return header;
    }

    private async Task<Result<PreparedReport>> PrepareAsync(CashReportFilters filters, CancellationToken cancellationToken)
    {
        var format = ParseFormat(filters.Format);
        if (format.IsFailure)
        {
            return format.Error;
        }

        // CAJ-03 RN-4: a cashier sees only the sessions they opened; the others need reports.cash.read.
        var userId = filters.UserId;
        if (!permissions.Has(PermissionCodes.ReportsCashRead))
        {
            if (!permissions.Has(PermissionCodes.CashSessionReadOwn))
            {
                return Error.From(ErrorCodes.Forbidden, detail: PermissionCodes.ReportsCashRead);
            }

            if (userId is { } other && other != actor.UserId)
            {
                return Error.From(ErrorCodes.Forbidden, detail: "You can only see the sessions you opened");
            }

            userId = actor.UserId;
        }

        var settings = await business.GetAsync(cancellationToken);
        if (settings is null)
        {
            return Error.From(ErrorCodes.SetupRequired);
        }

        var zone = TimeZoneInfo.FindSystemTimeZoneById(settings.Timezone);
        var to = filters.To ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(clock.UtcNow.UtcDateTime, zone));
        var from = filters.From ?? to.AddDays(-29);
        if (from > to)
        {
            return Error.Validation("from", "must not be after 'to'", "invalid_range");
        }

        if (to.DayNumber - from.DayNumber + 1 > MaxDays)
        {
            return Error.From(ErrorCodes.DateRangeTooLarge, detail: $"The range cannot exceed {MaxDays} days");
        }

        // Date cuts use the business time zone over the opening instant (CAJ-03 RN-3): [from 00:00, to + 1 day 00:00) local.
        var fromUtc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(from.ToDateTime(TimeOnly.MinValue), zone), TimeSpan.Zero);
        var toUtc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue), zone), TimeSpan.Zero);

        var rows = await queries.ListClosedSessionsAsync(new ClosedSessionFilter(fromUtc, toUtc, filters.BranchId, filters.RegisterId, userId, filters.OnlyOutOfTolerance), cancellationToken);
        var sales = await salesSummary.GetManyAsync([.. rows.Select(row => row.Id)], cancellationToken);
        var userIds = rows.SelectMany(row => new[] { row.OpenedBy, row.ApprovedBy ?? Guid.Empty })
            .Concat(sales.Values.SelectMany(value => value.SoldByCashier.Select(item => item.CashierId)))
            .Where(id => id != Guid.Empty)
            .Distinct();
        var names = await users.GetManyAsync(userIds, cancellationToken);

        return new PreparedReport(settings.BaseCurrency, settings.CurrencyMinorUnits, from, to, format.Value, rows, sales, names, settings);
    }

    private static Result<ReportFormat> ParseFormat(string? format) =>
        string.IsNullOrWhiteSpace(format) || format.Equals("json", StringComparison.OrdinalIgnoreCase)
            ? ReportFormat.Json
            : format.Equals("csv", StringComparison.OrdinalIgnoreCase)
                ? ReportFormat.Csv
                : format.Equals("pdf", StringComparison.OrdinalIgnoreCase)
                    ? ReportFormat.Pdf
                    : Error.Validation("format", "must be json, csv or pdf", "invalid");

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc), TimeSpan.Zero);
}
