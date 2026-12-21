// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Application.Services;

/// <summary>Everything the handlers need to know about the money of a session: the ledger, the expected amounts and the per-method view.</summary>
public sealed record SessionLedgerView(
    IReadOnlyList<LedgerRow> Rows,
    CashTotals Totals,
    IReadOnlyList<MethodExpected> NonCashExpected);

/// <summary>Builds the live summary of a session (CAJ-01) from the ledger, hiding the expected amounts when the blind close asks for it.</summary>
internal sealed class SessionViewBuilder(
    ICashLedgerStore ledger,
    ICashSessionRepository sessions,
    IPaymentMethodRepository methods,
    IBusinessSettingsReader business,
    IUserDirectory users,
    IBranchDirectory branches,
    CashSessionAccess access)
{
    /// <summary>Loads the ledger of a session.</summary>
    /// <param name="session">The cash session.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The ledger view.</returns>
    public async Task<SessionLedgerView> LoadLedgerAsync(CashSession session, CancellationToken cancellationToken)
    {
        var rows = await ledger.GetRowsAsync(session.Id, cancellationToken);
        return new SessionLedgerView(rows, ExpectedCashCalculator.Totals(session.OpeningFloat, rows), ExpectedCashCalculator.ByMethod(rows));
    }

    /// <summary>Builds the session view returned by the API.</summary>
    /// <param name="session">The cash session.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The session DTO.</returns>
    public async Task<CashSessionDto> BuildAsync(CashSession session, CancellationToken cancellationToken)
    {
        var view = await LoadLedgerAsync(session, cancellationToken);
        var hidden = !access.CanSeeExpected(session);
        var currency = (await business.GetAsync(cancellationToken))?.BaseCurrency ?? string.Empty;
        var names = await users.GetManyAsync([session.OpenedBy, .. new[] { session.HolderId, session.ClosedBy, session.ApprovedBy }.OfType<Guid>()], cancellationToken);
        var register = await branches.GetRegisterAsync(session.RegisterId, cancellationToken);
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
                expected,
                view.Totals.CustomerCreditPayments);

        return new CashSessionDto(
            session.Id,
            session.RegisterId,
            register?.Name,
            session.BranchId,
            session.Number,
            session.Status,
            session.OpenedBy,
            names.TryGetValue(session.OpenedBy, out var opener) ? opener.FullName : null,
            session.OpenedAt,
            session.HolderId,
            session.HolderId is { } holder && names.TryGetValue(holder, out var holderName) ? holderName.FullName : null,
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
            hidden ? null : session.DifferenceBeforeLateSync,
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
        var declared = session.DeclaredMethodCounts.ToDictionary(declaredMethodCount => declaredMethodCount.MethodId, item => item.Amount);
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
            var ids = view.NonCashExpected.Select(item => item.MethodId).Union(declared.Keys).Distinct();
            foreach (var id in ids)
            {
                var expected = view.NonCashExpected.FirstOrDefault(item => item.MethodId == id)?.Expected ?? 0m;
                lines.Add((id, expected, declared.TryGetValue(id, out var counted) ? counted : null));
            }
        }

        var found = await methods.GetManyAsync(lines.Select(line => line.MethodId), cancellationToken);
        var byId = found.ToDictionary(item => item.Id);
        return
        [
            .. lines
                .Where(line => byId.ContainsKey(line.MethodId))
                .Select(line =>
                {
                    var method = byId[line.MethodId];
                    var expected = hideExpected ? null : line.Expected;
                    return new SessionMethodTotalDto(
                        method.Id,
                        method.Code,
                        method.Name,
                        method.Kind,
                        expected,
                        line.Counted,
                        hideExpected || line.Counted is null || line.Expected is null ? null : line.Counted - line.Expected);
                })
                .OrderBy(line => byId[line.MethodId].SortOrder)
                .ThenBy(line => line.Code),
        ];
    }

    /// <summary>Converts a denomination count to its API representation.</summary>
    /// <param name="breakdown">The denomination count.</param>
    /// <returns>The counts by denomination, or null.</returns>
    public static IReadOnlyDictionary<string, int>? Format(CashBreakdown? breakdown) =>
        breakdown?.Counts.ToDictionary(count => count.Key.ToString("0.####", CultureInfo.InvariantCulture), item => item.Value);
}
