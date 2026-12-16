// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Application.Abstractions;

/// <summary>
/// Persistence port of cash sessions and the ledger. Everything runs in the transaction of the shared <c>IDbSession</c>.
/// <see cref="LockAsync"/> takes the row lock that serializes <c>start-closing</c>, closing, movements and sales (see
/// <c>ICashSessionGateway.EnsureCanSellAsync</c>).
/// </summary>
public interface ICashSessionRepository
{
    /// <summary>The session (tracked), or null.</summary>
    Task<CashSession?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary><c>SELECT ... FOR UPDATE</c> through EF (tracked): waits for the sales in flight and for other closers/movements.</summary>
    Task<CashSession?> LockAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// The session for an operation that arrives from the offline queue (OFF-02 RN-9): locked <c>FOR SHARE</c> like an online sale while it is OPEN or
    /// CLOSING, and tracked and locked <c>FOR UPDATE</c> once it is CLOSED, because the late sync rewrites its figures. Null when it does not exist.
    /// </summary>
    Task<CashSession?> LockForSyncAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Rewrites the expected amount (and the difference) of the stored totals of a CLOSED session after a late sync; a method without a row gets one counted at zero.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cashMethodId">The CASH method the closing totals were written with.</param>
    /// <param name="cashExpected">The expected cash.</param>
    /// <param name="nonCash">The expected amount of each other method.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>A task that completes when the rows were written.</returns>
    Task RewriteMethodTotalsAsync(Guid sessionId, Guid cashMethodId, decimal cashExpected, IReadOnlyList<MethodExpected> nonCash, CancellationToken cancellationToken);

    /// <summary>The OPEN or CLOSING session of the register (not tracked), or null.</summary>
    Task<CashSession?> GetCurrentForRegisterAsync(Guid registerId, CancellationToken cancellationToken);

    /// <summary>Transaction-scoped advisory lock: concurrent openings of the same register queue up (the unique index stays the safety net).</summary>
    Task LockRegisterForOpeningAsync(Guid registerId, CancellationToken cancellationToken);

    /// <summary>Next consecutive number of the register (row-locked counter: gap-free because it shares the transaction).</summary>
    Task<long> NextNumberAsync(Guid registerId, CancellationToken cancellationToken);

    /// <summary><c>float_left</c> of the latest CLOSED session of the register: the suggested float of the next opening.</summary>
    Task<decimal?> GetSuggestedFloatAsync(Guid registerId, CancellationToken cancellationToken);

    /// <summary>Starts tracking a new row.</summary>
    /// <param name="session">The cash session.</param>
    void Add(CashSession session);

    /// <summary>Starts tracking a new row.</summary>
    /// <param name="total">The per-method total.</param>
    void Add(CashSessionMethodTotal total);

    /// <summary>Loads the per-method totals of a session.</summary>
    /// <param name="sessionId">Cash session identifier.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The totals.</returns>
    Task<IReadOnlyList<CashSessionMethodTotal>> GetMethodTotalsAsync(Guid sessionId, CancellationToken cancellationToken);
}

/// <summary>Persistence port of the cash-session ledger lines.</summary>
public interface ICashLedgerStore
{
    /// <summary>Every ledger line of the session, as the expected-cash arithmetic needs it.</summary>
    Task<IReadOnlyList<LedgerRow>> GetRowsAsync(Guid sessionId, CancellationToken cancellationToken);

    /// <summary>Starts tracking a new row.</summary>
    /// <param name="entry">The ledger line.</param>
    void Add(CashSessionEntry entry);
}

/// <summary>Persistence port of cash movements and their reasons.</summary>
public interface IMovementRepository
{
    /// <summary>Starts tracking a new row.</summary>
    /// <param name="movement">The cash movement.</param>
    void Add(CashMovement movement);

    /// <summary>Loads a row by identifier.</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The row, or null when it does not exist.</returns>
    Task<CashMovement?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The reversal of the movement, or null when it was not reversed.</summary>
    Task<CashMovement?> GetReversalAsync(Guid movementId, CancellationToken cancellationToken);

    /// <summary>Next movement number of the session (call it while the session row is locked).</summary>
    Task<int> NextMovementNumberAsync(Guid sessionId, CancellationToken cancellationToken);

    /// <summary>Loads a movement reason by code.</summary>
    /// <param name="code">Reason or method code.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The reason, or null.</returns>
    Task<CashMovementReason?> GetReasonAsync(string code, CancellationToken cancellationToken);
}

/// <summary>Persistence port of payment methods.</summary>
public interface IPaymentMethodRepository
{
    /// <summary>Starts tracking a new row.</summary>
    /// <param name="method">The payment method.</param>
    void Add(PaymentMethod method);

    /// <summary>Marks the row for removal.</summary>
    /// <param name="method">The payment method.</param>
    void Remove(PaymentMethod method);

    /// <summary>Loads a row by identifier.</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The row, or null when it does not exist.</returns>
    Task<PaymentMethod?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// <c>SELECT ... FOR UPDATE</c> of the method row, loaded tracked: the writes that make history of a method hold it <c>FOR SHARE</c>, so the history read
    /// after this lock includes every write that could still commit with the old kind.
    /// </summary>
    Task<PaymentMethod?> LockMethodAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Tells whether a method with that code already exists.</summary>
    /// <param name="code">Reason or method code.</param>
    /// <param name="exceptId">Identifier to ignore (the method being edited).</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>True when the code is taken.</returns>
    Task<bool> CodeExistsAsync(string code, Guid? exceptId, CancellationToken cancellationToken);

    /// <summary>Lists the payment methods.</summary>
    /// <param name="active">Restricts to active (true) or inactive (false) methods; null for all.</param>
    /// <param name="branchId">Branch identifier.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The methods.</returns>
    Task<IReadOnlyList<PaymentMethod>> ListAsync(bool? active, Guid? branchId, CancellationToken cancellationToken);

    /// <summary>Loads several payment methods by identifier.</summary>
    /// <param name="ids">Identifiers to load.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The methods found.</returns>
    Task<IReadOnlyList<PaymentMethod>> GetManyAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken);

    /// <summary>The first active CASH method (by sort order); null when none is configured.</summary>
    Task<PaymentMethod?> GetCashMethodAsync(CancellationToken cancellationToken);

    /// <summary>Whether any ledger line references the method (it can then only be deactivated).</summary>
    Task<bool> IsUsedAsync(Guid methodId, CancellationToken cancellationToken);

    /// <summary>Whether a ledger line, the totals or the cash method of a closing, or a declared count reference the method: its kind is then part of the history and cannot change.</summary>
    Task<bool> HasHistoryAsync(Guid methodId, CancellationToken cancellationToken);

    /// <summary>The number of active CASH methods other than <paramref name="exceptId"/>.</summary>
    Task<int> CountOtherActiveCashMethodsAsync(Guid exceptId, CancellationToken cancellationToken);
}

/// <summary>Persistence port of the per-register cash settings.</summary>
public interface IRegisterCashSettingsRepository
{
    /// <summary>The stored settings (tracked), or null when the register uses the defaults.</summary>
    Task<RegisterCashSettings?> FindAsync(Guid registerId, CancellationToken cancellationToken);

    /// <summary>Starts tracking a new row.</summary>
    /// <param name="settings">The register cash settings.</param>
    void Add(RegisterCashSettings settings);
}

/// <summary>Unit of work of the Cash module: saves the tracked changes inside the shared session transaction.</summary>
public interface ICashUnitOfWork
{
    /// <summary>Persists the tracked changes.</summary>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The result of the operation.</returns>
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Makes the optimistic check of a PATCH compare against the version the client saw (<c>If-Match</c>).</summary>
    void SetExpectedVersion<TEntity>(TEntity entity, int expectedVersion)
        where TEntity : class, OpenPos.SharedKernel.Domain.IVersioned;

    /// <summary>Forgets every tracked change (a rejected operation must not leak into a later save of the same scope).</summary>
    void DiscardChanges();
}

/// <summary>The renderer of the Z report PDF (Infrastructure: MigraDoc).</summary>
public interface IZReportRenderer
{
    /// <summary>Renders the Z report as a PDF file.</summary>
    /// <param name="report">The Z report to render.</param>
    /// <returns>The PDF file.</returns>
    OpenPos.Application.Abstractions.Reporting.ExportedFile ToPdf(Sessions.ZReportDto report);
}

/// <summary>Read side (Dapper).</summary>
public interface ICashQueries
{
    /// <summary>Lists the movements of a session in recording order.</summary>
    /// <param name="sessionId">Cash session identifier.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The movements.</returns>
    Task<IReadOnlyList<Movements.CashMovementDto>> ListMovementsAsync(Guid sessionId, CancellationToken cancellationToken);

    /// <summary>CLOSED sessions opened in [fromUtc, toUtc) that match the filters.</summary>
    Task<IReadOnlyList<Reports.ClosedSessionRow>> ListClosedSessionsAsync(Reports.ClosedSessionFilter filter, CancellationToken cancellationToken);
}
