// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Json;

namespace OpenPos.Modules.Sales.Contracts;

/// <summary>What still blocks the closing of a cash session (CAJ-02 RN-3): DRAFT or PARKED sales and payments in PENDING.</summary>
public sealed record BlockingSales(IReadOnlyList<Guid> OpenSaleIds, int PendingPayments)
{
    public static BlockingSales None { get; } = new([], 0);

    public bool IsBlocked => OpenSaleIds.Count > 0 || PendingPayments > 0;
}

/// <summary>
/// Implemented by the Sales module (phase F5). Cash calls it, inside the closing transaction, before a session can be closed.
/// Until Sales registers its implementation, Cash uses a null object that reports nothing.
/// </summary>
public interface ISalesSessionProbe
{
    /// <summary>The DRAFT/PARKED sales of the session (their ids) and the number of its payments still PENDING.</summary>
    Task<BlockingSales> GetBlockingSalesAsync(Guid sessionId, CancellationToken cancellationToken = default);
}

/// <summary>One tax rate of the Z report: the base and the tax of the COMPLETED sales of the session.</summary>
public sealed record SessionTaxLine(
    string Name,
    [property: RateString] decimal Rate,
    [property: MoneyString] decimal TaxableBase,
    [property: MoneyString] decimal TaxAmount);

/// <summary>What a cashier sold in a (possibly shared) session (CAJ-03 RN-1).</summary>
public sealed record CashierSales(Guid CashierId, int SalesCount, [property: MoneyString] decimal Amount);

/// <summary>
/// Sales figures of one cash session for the Z report and the cash reports. All amounts are in the base currency; voided sales are
/// not part of <c>SalesCount</c>/<c>GrossTotal</c>.
/// </summary>
public sealed record SalesSessionSummary(
    int SalesCount,
    [property: MoneyString] decimal GrossTotal,
    [property: MoneyString] decimal DiscountsTotal,
    IReadOnlyList<SessionTaxLine> Taxes,
    int VoidsCount,
    [property: MoneyString] decimal VoidsAmount,
    string? FirstTicketNumber,
    string? LastTicketNumber,
    IReadOnlyList<CashierSales> SoldByCashier)
{
    public static SalesSessionSummary Empty { get; } = new(0, 0m, 0m, [], 0, 0m, null, null, []);
}

/// <summary>Implemented by Sales (F5). Cash uses a null object that returns <see cref="SalesSessionSummary.Empty"/> until then.</summary>
public interface ISalesSessionSummaryQuery
{
    Task<SalesSessionSummary> GetAsync(Guid sessionId, CancellationToken cancellationToken = default);

    /// <summary>Batch version for the reports; sessions without sales are present with an empty summary.</summary>
    Task<IReadOnlyDictionary<Guid, SalesSessionSummary>> GetManyAsync(IReadOnlyCollection<Guid> sessionIds, CancellationToken cancellationToken = default);
}
