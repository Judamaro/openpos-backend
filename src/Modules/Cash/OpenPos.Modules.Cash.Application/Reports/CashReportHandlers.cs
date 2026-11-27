// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Globalization;
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Application.Abstractions.Reporting;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Modules.Cash.Application.Abstractions;
using OpenPos.Modules.Cash.Application.Sessions;
using OpenPos.Modules.Cash.Domain;
using OpenPos.Modules.Identity.Contracts;
using OpenPos.Modules.Organization.Contracts;
using OpenPos.Modules.Sales.Contracts;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Json;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.Time;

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

public sealed record ClosedSessionFilter(DateTimeOffset FromUtc, DateTimeOffset ToUtc, Guid? BranchId, Guid? RegisterId, Guid? UserId, bool OnlyOutOfTolerance);

public enum ReportFormat
{
    Json,
    Csv,
    Pdf,
}

/// <summary>The query string of both CAJ-03 reports.</summary>
public sealed record CashReportFilters(DateOnly? From, DateOnly? To, Guid? BranchId, Guid? RegisterId, Guid? UserId, bool OnlyOutOfTolerance, string? Format);

/// <summary>A report as JSON, or the file it was exported to.</summary>
public sealed record ReportOutput<TBody>(TBody? Body, ExportedFile? File)
    where TBody : class;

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

public sealed record CashDifferencesReportDto(
    string Currency,
    DateOnly From,
    DateOnly To,
    IReadOnlyList<CashDifferenceRowDto> Data,
    CashDifferencesSummary Summary,
    string? NextCursor);

public sealed record CashierDifferenceDto(
    Guid UserId,
    string? Name,
    int Sessions,
    [property: MoneyString] decimal SurplusTotal,
    [property: MoneyString] decimal ShortageTotal,
    [property: MoneyString] decimal Net,
    int OutOfToleranceSessions,
    int AuthorizedVoids);

public sealed record CashDifferencesByCashierReportDto(
    string Currency,
    DateOnly From,
    DateOnly To,
    IReadOnlyList<CashierDifferenceDto> Data,
    string? NextCursor);

/// <summary>GET /reports/cash-differences (CAJ-03). Exporting (<c>format=csv|pdf</c>) also needs <c>reports.export</c> and is audited.</summary>
[Audited(PermissionCodes.ReportsExport)]
public sealed record CashDifferencesReportQuery(CashReportFilters Filters) : IQuery<ReportOutput<CashDifferencesReportDto>>;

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
        foreach (var id in p.Rows.Select(r => r.RegisterId).Distinct())
        {
            registers[id] = (await branches.GetRegisterAsync(id, cancellationToken))?.Name;
        }

        var branchNames = (await branches.ListAsync(cancellationToken)).ToDictionary(b => b.Id, b => b.Name);
        string? UserName(Guid? id) => id is { } value && p.Users.TryGetValue(value, out var user) ? user.FullName : null;

        var rows = p.Rows.Select(r => new CashDifferenceRowDto(
            r.Id,
            r.Number,
            r.RegisterId,
            registers.GetValueOrDefault(r.RegisterId),
            r.BranchId,
            branchNames.GetValueOrDefault(r.BranchId),
            r.OpenedBy,
            UserName(r.OpenedBy),
            Utc(r.OpenedAt),
            r.ClosedAt is { } closed ? Utc(closed) : null,
            r.ExpectedCash,
            r.CountedCash,
            r.CashDifference,
            r.ClosingTolerance,
            CashDifferencePolicy.IsOutOfTolerance(r.CashDifference, r.ClosingTolerance),
            r.ApprovedBy,
            UserName(r.ApprovedBy),
            r.ClosingNote,
            [.. (p.Sales.TryGetValue(r.Id, out var sales) ? sales.SoldByCashier : []).Select(c => new ZReportCashier(c.CashierId, UserName(c.CashierId), c.SalesCount, c.Amount))])).ToList();

        var summary = new CashDifferencesSummary(
            rows.Count,
            rows.Where(r => r.CashDifference > 0).Sum(r => r.CashDifference),
            rows.Where(r => r.CashDifference < 0).Sum(r => r.CashDifference),
            rows.Sum(r => r.CashDifference),
            rows.Count(r => r.OutOfTolerance));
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
            [.. rows.Select(r => (IReadOnlyList<object?>)[r.Number, r.RegisterName, r.BranchName, r.OpenedByName, r.OpenedAt, r.ClosedAt, r.ExpectedCash, r.CountedCash, r.CashDifference, r.Tolerance, r.OutOfTolerance, r.ApprovedByName, r.Note])],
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
            .GroupBy(r => r.OpenedBy)
            .Select(g => new CashierDifferenceDto(
                g.Key,
                p.Users.TryGetValue(g.Key, out var user) ? user.FullName : null,
                g.Count(),
                g.Where(r => r.CashDifference > 0).Sum(r => r.CashDifference),
                g.Where(r => r.CashDifference < 0).Sum(r => r.CashDifference),
                g.Sum(r => r.CashDifference),
                g.Count(r => CashDifferencePolicy.IsOutOfTolerance(r.CashDifference, r.ClosingTolerance)),
                g.Sum(r => p.Sales.TryGetValue(r.Id, out var sales) ? sales.VoidsCount : 0)))
            .OrderBy(c => c.Net)
            .ThenBy(c => c.Name)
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
            [.. rows.Select(r => (IReadOnlyList<object?>)[r.Name, r.Sessions, r.SurplusTotal, r.ShortageTotal, r.Net, r.OutOfToleranceSessions, r.AuthorizedVoids])],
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
        var sales = await salesSummary.GetManyAsync([.. rows.Select(r => r.Id)], cancellationToken);
        var userIds = rows.SelectMany(r => new[] { r.OpenedBy, r.ApprovedBy ?? Guid.Empty })
            .Concat(sales.Values.SelectMany(s => s.SoldByCashier.Select(c => c.CashierId)))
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
