// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Contracts;

/// <summary>A cash movement a terminal recorded while it was offline (OFF-02 RN-5, CAJ-04).</summary>
/// <param name="Id">The id the client generated.</param>
/// <param name="CashSessionId">The session the movement belongs to.</param>
/// <param name="Type">The direction of the money.</param>
/// <param name="Amount">The positive amount.</param>
/// <param name="Reason">The code of the reason of the catalog.</param>
/// <param name="Note">The free-form note.</param>
/// <param name="UserId">The user that recorded the movement on the terminal.</param>
public sealed record OfflineCashMovement(Guid Id, Guid CashSessionId, OfflineCashMovementType Type, [property: MoneyString] decimal Amount, string? Reason, string? Note, Guid? UserId);

/// <summary>The direction of an offline cash movement.</summary>
public enum OfflineCashMovementType
{
    /// <summary>Money put in the drawer.</summary>
    CashIn,

    /// <summary>Money taken out of the drawer.</summary>
    CashOut,
}

/// <summary>What recording an offline document in a cash session did.</summary>
/// <param name="DocumentId">The movement id (for a sale, the sale id).</param>
/// <param name="LateSync">True when the session was already closed: the document was recorded and the expected cash and the difference were recomputed.</param>
public sealed record CashSyncOutcome(Guid DocumentId, bool LateSync);

/// <summary>Applies the cash effects of the operations a terminal queued offline, inside the transaction that Sync opened (OFF-02 RN-9).</summary>
public interface ICashSyncApplier
{
    /// <summary>
    /// Locks the session of an offline operation and checks that it exists and belongs to the register of the terminal (CASH_SESSION_INVALID otherwise). An
    /// OPEN or CLOSING session is locked <c>FOR SHARE</c> like an online sale does; a CLOSED one <c>FOR UPDATE</c>, because the late sync rewrites its figures.
    /// Call it before any other lock of the operation so the order of the locks is the one of an online sale.
    /// </summary>
    /// <param name="sessionId">The session the client says the document belongs to.</param>
    /// <param name="registerId">The register of the terminal.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The session, or CASH_SESSION_INVALID.</returns>
    Task<Result<CashSessionInfo>> ResolveSessionAsync(Guid sessionId, Guid registerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records the payments of an offline sale in the session whatever its state. When the session is CLOSED the expected cash and the difference are
    /// recomputed from the ledger (the first late document keeps the original difference), <c>cash.session.late_sync</c> is audited and
    /// <c>cash.session_late_synced</c> is published. The session must have been resolved with <see cref="ResolveSessionAsync"/> in the same transaction.
    /// </summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="saleId">The sale.</param>
    /// <param name="payments">The payments of the sale.</param>
    /// <param name="terminalId">The terminal that pushed the sale: the audit entry of a late sync carries it, because the user of the document is only claimed by the terminal.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Whether the sale is a late sync, or the error that prevents recording.</returns>
    Task<Result<CashSyncOutcome>> RecordSalePaymentsAsync(Guid sessionId, Guid saleId, IReadOnlyList<SalePaymentEntry> payments, Guid terminalId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records an offline cash movement in its session (<c>cash.movement_recorded</c>, audited). A movement on a CLOSED session is flagged <c>late_sync</c>
    /// and recomputes the session like a late sale does. The withdrawal limits of the register are not applied: the money already moved.
    /// </summary>
    /// <param name="movement">The movement.</param>
    /// <param name="registerId">The register of the terminal.</param>
    /// <param name="terminalId">The terminal that pushed the movement: the audit entries carry it, because the user of the document is only claimed by the terminal.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The movement id and whether it is a late sync, CASH_SESSION_INVALID, or a validation error.</returns>
    Task<Result<CashSyncOutcome>> ApplyMovementAsync(OfflineCashMovement movement, Guid registerId, Guid terminalId, CancellationToken cancellationToken = default);
}
