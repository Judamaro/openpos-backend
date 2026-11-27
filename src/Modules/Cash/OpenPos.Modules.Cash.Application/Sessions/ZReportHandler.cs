// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Modules.Cash.Application.Abstractions;
using OpenPos.Modules.Cash.Application.Services;
using OpenPos.Modules.Cash.Domain;
using OpenPos.Modules.Identity.Contracts;
using OpenPos.Modules.Organization.Contracts;
using OpenPos.Modules.Sales.Contracts;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.Time;

namespace OpenPos.Modules.Cash.Application.Sessions;

/// <summary>Builds the Z report (CAJ-02 RN-7) of a closed session: ledger totals, method totals, movements and the Sales figures.</summary>
internal sealed class ZReportHandler(
    ICashSessionRepository sessions,
    ICashQueries queries,
    SessionViewBuilder view,
    CashSessionAccess access,
    IBusinessSettingsReader business,
    IBranchDirectory branches,
    IUserDirectory users,
    ISalesSessionSummaryQuery salesSummary,
    IZReportRenderer renderer,
    IClock clock) : IQueryHandler<GetZReportQuery, ZReportResult>
{
    public async Task<Result<ZReportResult>> Handle(GetZReportQuery query, CancellationToken cancellationToken)
    {
        var session = await sessions.GetAsync(query.SessionId, cancellationToken);
        if (session is null)
        {
            return Error.NotFound("Cash session not found");
        }

        var allowed = access.EnsureCanView(session);
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        if (session.Status != SessionStatus.Closed)
        {
            return Error.From(ErrorCodes.InvalidState, detail: "The Z report is produced when the session is CLOSED");
        }

        var settings = await business.GetAsync(cancellationToken);
        if (settings is null)
        {
            return Error.From(ErrorCodes.SetupRequired);
        }

        var ledgerView = await view.LoadLedgerAsync(session, cancellationToken);
        var methodTotals = await view.MethodTotalsAsync(session, ledgerView, hideExpected: false, cancellationToken);
        var movements = await queries.ListMovementsAsync(session.Id, cancellationToken);
        var sales = await salesSummary.GetAsync(session.Id, cancellationToken);
        var register = await branches.GetRegisterAsync(session.RegisterId, cancellationToken);
        var branch = await branches.GetAsync(session.BranchId, cancellationToken);

        var userIds = new[] { session.OpenedBy, session.ClosedBy, session.ApprovedBy }.OfType<Guid>()
            .Concat(sales.SoldByCashier.Select(c => c.CashierId));
        var names = await users.GetManyAsync(userIds, cancellationToken);
        string? Name(Guid? id) => id is { } value && names.TryGetValue(value, out var user) ? user.FullName : null;

        var difference = session.CashDifference ?? 0m;
        var report = new ZReportDto(
            clock.UtcNow,
            settings.BaseCurrency,
            settings.CurrencyMinorUnits,
            settings.Timezone,
            new ZReportBusiness(settings.LegalName, settings.TradeName, settings.TaxId, settings.Address, settings.City),
            new ZReportSession(
                session.Id,
                session.Number,
                session.RegisterId,
                register?.Name,
                session.BranchId,
                branch?.Name,
                session.OpenedAt,
                session.ClosedAt,
                session.OpenedBy,
                Name(session.OpenedBy),
                session.ClosedBy,
                Name(session.ClosedBy),
                session.ApprovedBy,
                Name(session.ApprovedBy),
                session.OpeningNote,
                session.ClosingNote),
            new ZReportCash(
                session.OpeningFloat,
                ledgerView.Totals.CashSales,
                ledgerView.Totals.CashRefunds,
                ledgerView.Totals.MovementsIn,
                ledgerView.Totals.MovementsOut,
                session.ExpectedCash ?? 0m,
                session.CountedCash ?? 0m,
                difference,
                session.ClosingTolerance,
                CashDifferencePolicy.IsOutOfTolerance(difference, session.ClosingTolerance),
                ledgerView.Totals.VaultDrops,
                session.FloatLeft ?? 0m),
            methodTotals,
            new ZReportSales(
                sales.SalesCount,
                sales.GrossTotal,
                sales.DiscountsTotal,
                [.. sales.Taxes.Select(t => new ZReportTax(t.Name, t.Rate, t.TaxableBase, t.TaxAmount))],
                sales.VoidsCount,
                sales.VoidsAmount,
                sales.FirstTicketNumber,
                sales.LastTicketNumber,
                [.. sales.SoldByCashier.Select(c => new ZReportCashier(c.CashierId, Name(c.CashierId), c.SalesCount, c.Amount))]),
            movements);

        return new ZReportResult(report, query.Pdf ? renderer.ToPdf(report) : null);
    }
}
