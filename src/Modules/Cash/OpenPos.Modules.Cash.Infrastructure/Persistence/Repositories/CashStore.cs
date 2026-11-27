// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Cash.Application.Abstractions;
using OpenPos.Modules.Cash.Domain;
using OpenPos.SharedKernel.Domain;

namespace OpenPos.Modules.Cash.Infrastructure.Persistence.Repositories;

/// <summary>Row locks, ledger reads and the other writes of the module. Everything shares the request transaction.</summary>
internal sealed class CashStore(CashDbContext db, IDbSession session) :
    ICashSessionRepository,
    ICashLedgerStore,
    IMovementRepository,
    IPaymentMethodRepository,
    IRegisterCashSettingsRepository,
    ICashUnitOfWork
{
    // ----- sessions -------------------------------------------------------------------------------------------------------------

    Task<CashSession?> ICashSessionRepository.GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.CashSessions.SingleOrDefaultAsync(s => s.Id == id, cancellationToken);

    public async Task<CashSession?> LockAsync(Guid id, CancellationToken cancellationToken)
    {
        var rows = await db.CashSessions
            .FromSqlInterpolated($"SELECT * FROM cash.cash_sessions WHERE id = {id} FOR UPDATE")
            .AsTracking()
            .ToListAsync(cancellationToken);
        return rows.SingleOrDefault();
    }

    public Task<CashSession?> GetCurrentForRegisterAsync(Guid registerId, CancellationToken cancellationToken) =>
        db.CashSessions.AsNoTracking()
            .Where(s => s.RegisterId == registerId && (s.Status == SessionStatus.Open || s.Status == SessionStatus.Closing))
            .SingleOrDefaultAsync(cancellationToken);

    public Task LockRegisterForOpeningAsync(Guid registerId, CancellationToken cancellationToken) =>
        session.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", new { key = "cash:open:" + registerId }, cancellationToken);

    public async Task<long> NextNumberAsync(Guid registerId, CancellationToken cancellationToken) =>
        await session.ExecuteScalarAsync<long>(
            """
            INSERT INTO cash.cash_session_counters (register_id, last_number) VALUES (@registerId, 1)
            ON CONFLICT (register_id) DO UPDATE SET last_number = cash_session_counters.last_number + 1
            RETURNING last_number
            """,
            new { registerId },
            cancellationToken);

    public Task<decimal?> GetSuggestedFloatAsync(Guid registerId, CancellationToken cancellationToken) =>
        db.CashSessions.AsNoTracking()
            .Where(s => s.RegisterId == registerId && s.Status == SessionStatus.Closed)
            .OrderByDescending(s => s.Number)
            .Select(s => s.FloatLeft)
            .FirstOrDefaultAsync(cancellationToken);

    public void Add(CashSession cashSession) => db.CashSessions.Add(cashSession);

    public void Add(CashSessionMethodTotal total) => db.MethodTotals.Add(total);

    public async Task<IReadOnlyList<CashSessionMethodTotal>> GetMethodTotalsAsync(Guid sessionId, CancellationToken cancellationToken) =>
        await db.MethodTotals.AsNoTracking().Where(t => t.SessionId == sessionId).ToListAsync(cancellationToken);

    // ----- ledger ---------------------------------------------------------------------------------------------------------------

    public async Task<IReadOnlyList<LedgerRow>> GetRowsAsync(Guid sessionId, CancellationToken cancellationToken) =>
        await db.Entries.AsNoTracking()
            .Where(e => e.SessionId == sessionId)
            .Select(e => new LedgerRow(e.Type, e.KindSnapshot, e.PaymentMethodId, e.Amount))
            .ToListAsync(cancellationToken);

    public void Add(CashSessionEntry entry) => db.Entries.Add(entry);

    // ----- movements ------------------------------------------------------------------------------------------------------------

    public void Add(CashMovement movement) => db.Movements.Add(movement);

    Task<CashMovement?> IMovementRepository.GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Movements.AsNoTracking().SingleOrDefaultAsync(m => m.Id == id, cancellationToken);

    public Task<CashMovement?> GetReversalAsync(Guid movementId, CancellationToken cancellationToken) =>
        db.Movements.AsNoTracking().SingleOrDefaultAsync(m => m.ReversesId == movementId, cancellationToken);

    public async Task<int> NextMovementNumberAsync(Guid sessionId, CancellationToken cancellationToken) =>
        await session.ExecuteScalarAsync<int>("SELECT coalesce(max(number), 0) + 1 FROM cash.cash_movements WHERE session_id = @sessionId", new { sessionId }, cancellationToken);

    public Task<CashMovementReason?> GetReasonAsync(string code, CancellationToken cancellationToken) =>
        db.MovementReasons.AsNoTracking().SingleOrDefaultAsync(r => r.Code == code, cancellationToken);

    // ----- payment methods ------------------------------------------------------------------------------------------------------

    public void Add(PaymentMethod method) => db.PaymentMethods.Add(method);

    public void Remove(PaymentMethod method) => db.PaymentMethods.Remove(method);

    Task<PaymentMethod?> IPaymentMethodRepository.GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.PaymentMethods.SingleOrDefaultAsync(m => m.Id == id, cancellationToken);

    public Task<bool> CodeExistsAsync(string code, Guid? exceptId, CancellationToken cancellationToken) =>
        db.PaymentMethods.AnyAsync(m => m.Code == code && (exceptId == null || m.Id != exceptId), cancellationToken);

    public async Task<IReadOnlyList<PaymentMethod>> ListAsync(bool? active, Guid? branchId, CancellationToken cancellationToken)
    {
        var query = db.PaymentMethods.AsNoTracking().AsQueryable();
        if (active is { } flag)
        {
            query = flag
                ? query.Where(m => m.Status == PaymentMethodStatus.Active)
                : query.Where(m => m.Status == PaymentMethodStatus.Inactive);
        }

        if (branchId is { } branch)
        {
            query = query.Where(m => m.BranchIds == null || m.BranchIds.Contains(branch));
        }

        return await query.OrderBy(m => m.SortOrder).ThenBy(m => m.Name).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PaymentMethod>> GetManyAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var list = ids.Distinct().ToArray();
        return list.Length == 0 ? [] : await db.PaymentMethods.AsNoTracking().Where(m => list.Contains(m.Id)).ToListAsync(cancellationToken);
    }

    public Task<PaymentMethod?> GetCashMethodAsync(CancellationToken cancellationToken) =>
        db.PaymentMethods.AsNoTracking()
            .Where(m => m.Kind == PaymentKind.Cash && m.Status == PaymentMethodStatus.Active)
            .OrderBy(m => m.SortOrder).ThenBy(m => m.Code)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<bool> IsUsedAsync(Guid methodId, CancellationToken cancellationToken) =>
        db.Entries.AnyAsync(e => e.PaymentMethodId == methodId, cancellationToken);

    public Task<int> CountOtherActiveCashMethodsAsync(Guid exceptId, CancellationToken cancellationToken) =>
        db.PaymentMethods.CountAsync(m => m.Id != exceptId && m.Kind == PaymentKind.Cash && m.Status == PaymentMethodStatus.Active, cancellationToken);

    // ----- register settings ----------------------------------------------------------------------------------------------------

    public Task<RegisterCashSettings?> FindAsync(Guid registerId, CancellationToken cancellationToken) =>
        db.RegisterSettings.SingleOrDefaultAsync(s => s.Id == registerId, cancellationToken);

    public void Add(RegisterCashSettings settings) => db.RegisterSettings.Add(settings);

    // ----- unit of work ---------------------------------------------------------------------------------------------------------

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    public void SetExpectedVersion<TEntity>(TEntity entity, int expectedVersion)
        where TEntity : class, IVersioned =>
        db.SetExpectedVersion(entity, expectedVersion);

    public void DiscardChanges() => db.ChangeTracker.Clear();
}
