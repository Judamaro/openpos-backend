// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Globalization;
using OpenPos.Modules.Cash.Application.Abstractions;
using OpenPos.Modules.Cash.Application.Sessions;
using OpenPos.Modules.Cash.Domain;
using OpenPos.Modules.Identity.Contracts;
using OpenPos.Modules.Organization.Contracts;

namespace OpenPos.Modules.Cash.Application.Services;

/// <summary>Everything the handlers need to know about the money of a session: the ledger, the expected amounts and the per-method view.</summary>
public sealed record SessionLedgerView(
    IReadOnlyList<LedgerRow> Rows,
    CashTotals Totals,
    IReadOnlyList<MethodExpected> NonCashExpected);

/// <summary>Builds the live summary of a session (CAJ-01) from the ledger, hiding the expected amounts when the blind close asks for it.</summary>
public sealed class SessionViewBuilder(
    ICashLedgerStore ledger,
    ICashSessionRepository sessions,
    IPaymentMethodRepository methods,
    IBusinessSettingsReader business,
    IUserDirectory users,
    CashSessionAccess access)
{
    public async Task<SessionLedgerView> LoadLedgerAsync(CashSession session, CancellationToken cancellationToken)
    {
        var rows = await ledger.GetRowsAsync(session.Id, cancellationToken);
        return new SessionLedgerView(rows, ExpectedCashCalculator.Totals(session.OpeningFloat, rows), ExpectedCashCalculator.ByMethod(rows));
    }

    public async Task<CashSessionDto> BuildAsync(CashSession session, CancellationToken cancellationToken)
    {
        var view = await LoadLedgerAsync(session, cancellationToken);
        var hidden = !access.CanSeeExpected(session);
        var currency = (await business.GetAsync(cancellationToken))?.BaseCurrency ?? string.Empty;
        var names = await users.GetManyAsync([session.OpenedBy, .. new[] { session.ClosedBy, session.ApprovedBy }.OfType<Guid>()], cancellationToken);
        var totals = await MethodTotalsAsync(session, view, hidden, cancellationToken);

        // The expected cash of a closed session is the stored snapshot (the ledger also holds the closing's vault drop by then).
        var expected = session.Status == SessionStatus.Closed ? session.ExpectedCash ?? view.Totals.ExpectedCash : view.Totals.ExpectedCash;
        var summary = hidden
            ? null
            : new CashSummaryDto(
                view.Totals.OpeningFloat,
                view.Totals.CashSales,
                view.Totals.CashRefunds,
                view.Totals.MovementsIn,
                view.Totals.MovementsOut,
                view.Totals.VaultDrops,
                expected);

        return new CashSessionDto(
            session.Id,
            session.RegisterId,
            session.BranchId,
            session.Number,
            session.Status,
            session.OpenedBy,
            names.TryGetValue(session.OpenedBy, out var opener) ? opener.FullName : null,
            session.OpenedAt,
            session.OpeningFloat,
            Format(session.OpeningBreakdown),
            session.SuggestedFloat,
            session.OpeningNote,
            session.AllowShared,
            session.BlindClose,
            session.ClosingTolerance,
            currency,
            session.ClosingStartedAt,
            session.IsDeclared,
            session.CountedCash,
            Format(session.ClosingBreakdown),
            session.FloatLeft,
            session.ClosedBy,
            session.ClosedBy is { } closer && names.TryGetValue(closer, out var closerName) ? closerName.FullName : null,
            session.ClosedAt,
            hidden ? null : session.ExpectedCash,
            hidden ? null : session.CashDifference,
            session.ClosingNote,
            session.ApprovedBy,
            hidden,
            summary,
            totals,
            session.Version);
    }

    /// <summary>The per-method rows: the stored totals once closed, otherwise the ledger's expected amounts next to what was declared.</summary>
    public async Task<IReadOnlyList<SessionMethodTotalDto>> MethodTotalsAsync(CashSession session, SessionLedgerView view, bool hideExpected, CancellationToken cancellationToken)
    {
        var declared = session.DeclaredMethodCounts.ToDictionary(c => c.MethodId, c => c.Amount);
        var lines = new List<(Guid MethodId, decimal? Expected, decimal? Counted)>();

        if (session.Status == SessionStatus.Closed)
        {
            foreach (var total in await sessions.GetMethodTotalsAsync(session.Id, cancellationToken))
            {
                lines.Add((total.PaymentMethodId, total.ExpectedAmount, total.CountedAmount));
            }
        }
        else
        {
            var ids = view.NonCashExpected.Select(m => m.MethodId).Union(declared.Keys).Distinct();
            foreach (var id in ids)
            {
                var expected = view.NonCashExpected.FirstOrDefault(m => m.MethodId == id)?.Expected ?? 0m;
                lines.Add((id, expected, declared.TryGetValue(id, out var counted) ? counted : null));
            }
        }

        var found = await methods.GetManyAsync(lines.Select(l => l.MethodId), cancellationToken);
        var byId = found.ToDictionary(m => m.Id);
        return
        [
            .. lines
                .Where(l => byId.ContainsKey(l.MethodId))
                .Select(l =>
                {
                    var method = byId[l.MethodId];
                    var expected = hideExpected ? null : l.Expected;
                    return new SessionMethodTotalDto(
                        method.Id,
                        method.Code,
                        method.Name,
                        method.Kind,
                        expected,
                        l.Counted,
                        hideExpected || l.Counted is null || l.Expected is null ? null : l.Counted - l.Expected);
                })
                .OrderBy(l => byId[l.MethodId].SortOrder)
                .ThenBy(l => l.Code),
        ];
    }

    public static IReadOnlyDictionary<string, int>? Format(CashBreakdown? breakdown) =>
        breakdown?.Counts.ToDictionary(c => c.Key.ToString("0.####", CultureInfo.InvariantCulture), c => c.Value);
}
