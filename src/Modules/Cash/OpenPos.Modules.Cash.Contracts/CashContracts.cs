// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Cash.Contracts;

/// <summary>Well-known ids of the payment methods seeded by the Cash migration (they are ordinary rows and may be edited).</summary>
public static class PaymentMethodIds
{
    /// <summary><c>cash</c>: Efectivo (CASH, opens the drawer).</summary>
    public static readonly Guid Cash = new("01930000-0000-7000-8000-00000000ca01");

    /// <summary><c>card</c>: Tarjeta datafono (CARD, requires a reference).</summary>
    public static readonly Guid Card = new("01930000-0000-7000-8000-00000000ca02");

    /// <summary><c>transfer</c>: Transferencia (TRANSFER, requires a reference).</summary>
    public static readonly Guid Transfer = new("01930000-0000-7000-8000-00000000ca03");
}

/// <summary>Kind of a payment method (PAG-01 RN-1). Only CASH moves the drawer.</summary>
public enum PaymentMethodKind
{
    Cash,
    Card,
    Transfer,
    Voucher,
    StoreCredit,
    Other,
}

public enum CashSessionState
{
    Open,
    Closing,
    Closed,
}

/// <summary>A payment method as Sales needs it. <see cref="BranchIds"/> null means every branch.</summary>
public sealed record PaymentMethodInfo(
    Guid Id,
    string Code,
    string Name,
    PaymentMethodKind Kind,
    bool RequiresReference,
    bool OpensDrawer,
    bool IsActive,
    IReadOnlyList<Guid>? BranchIds)
{
    public bool IsAvailableIn(Guid branchId) => IsActive && (BranchIds is null || BranchIds.Contains(branchId));
}

/// <summary>Resolves payment methods for <c>complete</c> (PAG-01). Joins the caller's transaction.</summary>
public interface IPaymentMethodCatalog
{
    /// <summary>The methods that exist among <paramref name="ids"/> (active or not), in no particular order.</summary>
    Task<IReadOnlyList<PaymentMethodInfo>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default);

    /// <summary>The methods that exist among <paramref name="codes"/> (case-insensitive: the spec example sends <c>"cash"</c> as <c>method_id</c>).</summary>
    Task<IReadOnlyList<PaymentMethodInfo>> GetByCodesAsync(IEnumerable<string> codes, CancellationToken cancellationToken = default);

    /// <summary>Active methods offered in the branch (null = every active method), by <c>sort_order</c>.</summary>
    Task<IReadOnlyList<PaymentMethodInfo>> ListActiveAsync(Guid? branchId = null, CancellationToken cancellationToken = default);
}

/// <summary>A cash session as Sales needs it to decide where a sale goes.</summary>
public sealed record CashSessionInfo(
    Guid Id,
    Guid RegisterId,
    Guid BranchId,
    long Number,
    Guid OpenedBy,
    CashSessionState Status,
    bool AllowShared,
    DateTimeOffset OpenedAt);

/// <summary>
/// Gate that Sales passes through before it sells in a session (CAJ-01 RN-4, CAJ-02 RN-1). Runs in the caller's transaction.
/// </summary>
public interface ICashSessionGateway
{
    /// <summary>The OPEN or CLOSING session of the register, or null when there is none.</summary>
    Task<CashSessionInfo?> GetOpenSessionForRegisterAsync(Guid registerId, CancellationToken cancellationToken = default);

    Task<CashSessionInfo?> GetSessionAsync(Guid sessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Locks the session row <c>FOR SHARE</c> until the caller's transaction ends (so <c>start-closing</c>, which needs it
    /// <c>FOR UPDATE</c>, waits for the sales in flight and a sale that arrives afterwards sees CLOSING) and checks:
    /// NO_OPEN_CASH_SESSION (unknown session), CASH_SESSION_CLOSED (CLOSING or CLOSED), and the shared-session rule: a cashier other than
    /// the opener needs the register to allow shared sessions and <paramref name="canUseSharedSessions"/> (permission
    /// <c>cash.session.use_shared</c>), otherwise FORBIDDEN. Succeeds with the session.
    /// </summary>
    Task<Result<CashSessionInfo>> EnsureCanSellAsync(Guid sessionId, Guid cashierId, bool canUseSharedSessions, CancellationToken cancellationToken = default);
}

/// <summary>One payment of a sale as the cash ledger records it.</summary>
/// <param name="MethodId">The payment method.</param>
/// <param name="Kind">Snapshot of the method kind.</param>
/// <param name="Amount">Applied to the sale (without the change).</param>
/// <param name="TenderedAmount">Only CASH: what the customer handed over. The ledger records <c>tendered - change</c> (PAG-02 RN-2).</param>
/// <param name="ChangeAmount">Only CASH: the change given back.</param>
public sealed record SalePaymentEntry(Guid MethodId, PaymentMethodKind Kind, decimal Amount, decimal? TenderedAmount = null, decimal ChangeAmount = 0m);

/// <summary>One refunded payment of a voided sale.</summary>
public sealed record SaleRefundEntry(Guid MethodId, PaymentMethodKind Kind, decimal Amount);

/// <summary>
/// Append-only cash ledger (spec section 6): Cash owns the money effects of sales. Both calls run in the caller's transaction and are
/// idempotent per sale id (a repeated call records nothing new).
/// </summary>
public interface ICashLedger
{
    /// <summary>Records the payments of a completed sale in the session (PAG-01 RN-7). The session must be OPEN.</summary>
    Task<Result> RecordSalePaymentsAsync(Guid sessionId, Guid saleId, IReadOnlyList<SalePaymentEntry> payments, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records the refunds of a voided sale as outflows of the <b>current open session</b> (POS-06 RN-3: also for a sale of a closed
    /// session, whose own session stays untouched). The session must be OPEN.
    /// </summary>
    Task<Result> RecordSaleRefundAsync(Guid currentOpenSessionId, Guid saleId, IReadOnlyList<SaleRefundEntry> refunds, CancellationToken cancellationToken = default);
}
