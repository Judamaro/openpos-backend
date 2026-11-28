// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Contracts;

/// <summary>
/// Append-only cash ledger (spec section 6): Cash owns the money effects of sales. Both calls run in the caller's transaction and are
/// idempotent per sale id (a repeated call records nothing new).
/// </summary>
public interface ICashLedger
{
    /// <summary>Records the payments of a completed sale in the session (PAG-01 RN-7). The session must be OPEN.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="saleId">The sale.</param>
    /// <param name="payments">The payments of the sale.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the error that prevents recording.</returns>
    Task<Result> RecordSalePaymentsAsync(Guid sessionId, Guid saleId, IReadOnlyList<SalePaymentEntry> payments, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records the refunds of a voided sale as outflows of the <b>current open session</b> (POS-06 RN-3: also for a sale of a closed
    /// session, whose own session stays untouched). The session must be OPEN.
    /// </summary>
    /// <param name="currentOpenSessionId">The open session of the cashier that voids the sale.</param>
    /// <param name="saleId">The voided sale.</param>
    /// <param name="refunds">The refunded payments.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the error that prevents recording.</returns>
    Task<Result> RecordSaleRefundAsync(Guid currentOpenSessionId, Guid saleId, IReadOnlyList<SaleRefundEntry> refunds, CancellationToken cancellationToken = default);
}
