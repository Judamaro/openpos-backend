// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Modules.Cash.Domain;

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

    /// <summary>The OPEN or CLOSING session of the register (not tracked), or null.</summary>
    Task<CashSession?> GetCurrentForRegisterAsync(Guid registerId, CancellationToken cancellationToken);

    /// <summary>Transaction-scoped advisory lock: concurrent openings of the same register queue up (the unique index stays the safety net).</summary>
    Task LockRegisterForOpeningAsync(Guid registerId, CancellationToken cancellationToken);

    /// <summary>Next consecutive number of the register (row-locked counter: gap-free because it shares the transaction).</summary>
    Task<long> NextNumberAsync(Guid registerId, CancellationToken cancellationToken);

    /// <summary><c>float_left</c> of the latest CLOSED session of the register: the suggested float of the next opening.</summary>
    Task<decimal?> GetSuggestedFloatAsync(Guid registerId, CancellationToken cancellationToken);

    void Add(CashSession session);

    void Add(CashSessionMethodTotal total);

    Task<IReadOnlyList<CashSessionMethodTotal>> GetMethodTotalsAsync(Guid sessionId, CancellationToken cancellationToken);
}

public interface ICashLedgerStore
{
    /// <summary>Every ledger line of the session, as the expected-cash arithmetic needs it.</summary>
    Task<IReadOnlyList<LedgerRow>> GetRowsAsync(Guid sessionId, CancellationToken cancellationToken);

    void Add(CashSessionEntry entry);
}

public interface IMovementRepository
{
    void Add(CashMovement movement);

    Task<CashMovement?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The reversal of the movement, or null when it was not reversed.</summary>
    Task<CashMovement?> GetReversalAsync(Guid movementId, CancellationToken cancellationToken);

    /// <summary>Next movement number of the session (call it while the session row is locked).</summary>
    Task<int> NextMovementNumberAsync(Guid sessionId, CancellationToken cancellationToken);

    Task<CashMovementReason?> GetReasonAsync(string code, CancellationToken cancellationToken);
}

public interface IPaymentMethodRepository
{
    void Add(PaymentMethod method);

    void Remove(PaymentMethod method);

    Task<PaymentMethod?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> CodeExistsAsync(string code, Guid? exceptId, CancellationToken cancellationToken);

    Task<IReadOnlyList<PaymentMethod>> ListAsync(bool? active, Guid? branchId, CancellationToken cancellationToken);

    Task<IReadOnlyList<PaymentMethod>> GetManyAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken);

    /// <summary>The first active CASH method (by sort order); null when none is configured.</summary>
    Task<PaymentMethod?> GetCashMethodAsync(CancellationToken cancellationToken);

    /// <summary>Whether any ledger line references the method (it can then only be deactivated).</summary>
    Task<bool> IsUsedAsync(Guid methodId, CancellationToken cancellationToken);

    /// <summary>The number of active CASH methods other than <paramref name="exceptId"/>.</summary>
    Task<int> CountOtherActiveCashMethodsAsync(Guid exceptId, CancellationToken cancellationToken);
}

public interface IRegisterCashSettingsRepository
{
    /// <summary>The stored settings (tracked), or null when the register uses the defaults.</summary>
    Task<RegisterCashSettings?> FindAsync(Guid registerId, CancellationToken cancellationToken);

    void Add(RegisterCashSettings settings);
}

public interface ICashUnitOfWork
{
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
    OpenPos.Application.Abstractions.Reporting.ExportedFile ToPdf(Sessions.ZReportDto report);
}

/// <summary>Read side (Dapper).</summary>
public interface ICashQueries
{
    Task<IReadOnlyList<Movements.CashMovementDto>> ListMovementsAsync(Guid sessionId, CancellationToken cancellationToken);

    /// <summary>CLOSED sessions opened in [fromUtc, toUtc) that match the filters.</summary>
    Task<IReadOnlyList<Reports.ClosedSessionRow>> ListClosedSessionsAsync(Reports.ClosedSessionFilter filter, CancellationToken cancellationToken);
}
