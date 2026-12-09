// SPDX-License-Identifier: AGPL-3.0-or-later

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
        db.CashSessions.SingleOrDefaultAsync(cashSession => cashSession.Id == id, cancellationToken);

    public async Task<CashSession?> LockAsync(Guid id, CancellationToken cancellationToken)
    {
        var rows = await db.CashSessions
            .FromSqlInterpolated($"SELECT * FROM cash.cash_sessions WHERE id = {id} FOR UPDATE")
            .AsTracking()
            .ToListAsync(cancellationToken);
        return rows.SingleOrDefault();
    }

    public async Task<CashSession?> LockForSyncAsync(Guid id, CancellationToken cancellationToken)
    {
        var status = await session.QueryFirstOrDefaultAsync<string>("SELECT status FROM cash.cash_sessions WHERE id = @id", new { id }, cancellationToken);
        if (status is null)
        {
            return null;
        }

        if (status != "CLOSED")
        {
            var shared = (await db.CashSessions
                .FromSqlInterpolated($"SELECT * FROM cash.cash_sessions WHERE id = {id} FOR SHARE")
                .AsNoTracking()
                .ToListAsync(cancellationToken)).SingleOrDefault();
            if (shared is null || shared.Status != SessionStatus.Closed)
            {
                return shared;
            }
        }

        return await LockAsync(id, cancellationToken);
    }

    public async Task RewriteMethodTotalsAsync(Guid sessionId, Guid? cashMethodId, decimal cashExpected, IReadOnlyList<MethodExpected> nonCash, CancellationToken cancellationToken)
    {
        const string upsert =
            """
            INSERT INTO cash.cash_session_method_totals (session_id, payment_method_id, expected_amount, counted_amount, difference)
            VALUES (@sessionId, @methodId, @expected, 0, -@expected)
            ON CONFLICT (session_id, payment_method_id) DO UPDATE
               SET expected_amount = EXCLUDED.expected_amount, difference = cash_session_method_totals.counted_amount - EXCLUDED.expected_amount
            """;

        // The rows are written by SQL, outside the save of the context: they take the lock protocol of the kind here (CashDbContext). The cash row of a closing
        // recorded before its method was may fall back to the configured cash method, which may have no history yet: it must still be CASH under the lock.
        var ids = nonCash.Select(method => method.MethodId).Append(cashMethodId ?? Guid.Empty).Where(id => id != Guid.Empty).Distinct().Order().ToArray();
        if (ids.Length > 0)
        {
            var kinds = (await db.PaymentMethods
                    .FromSqlInterpolated($"SELECT * FROM cash.payment_methods WHERE id = ANY({ids}) ORDER BY id FOR SHARE")
                    .AsNoTracking()
                    .ToListAsync(cancellationToken))
                .ToDictionary(method => method.Id, method => method.Kind);
            if (cashMethodId is { } locked && kinds.TryGetValue(locked, out var kind) && kind != PaymentKind.Cash)
            {
                throw new PaymentMethodKindChangedException();
            }
        }

        if (cashMethodId is { } cash)
        {
            await session.ExecuteAsync(upsert, new { sessionId, methodId = cash, expected = cashExpected }, cancellationToken);
        }

        foreach (var method in nonCash)
        {
            await session.ExecuteAsync(upsert, new { sessionId, methodId = method.MethodId, expected = method.Expected }, cancellationToken);
        }
    }

    public Task<CashSession?> GetCurrentForRegisterAsync(Guid registerId, CancellationToken cancellationToken) =>
        db.CashSessions.AsNoTracking()
            .Where(item => item.RegisterId == registerId && (item.Status == SessionStatus.Open || item.Status == SessionStatus.Closing))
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
            .Where(item => item.RegisterId == registerId && item.Status == SessionStatus.Closed)
            .OrderByDescending(item => item.Number)
            .Select(item => item.FloatLeft)
            .FirstOrDefaultAsync(cancellationToken);

    public void Add(CashSession cashSession) => db.CashSessions.Add(cashSession);

    public void Add(CashSessionMethodTotal total) => db.MethodTotals.Add(total);

    public async Task<IReadOnlyList<CashSessionMethodTotal>> GetMethodTotalsAsync(Guid sessionId, CancellationToken cancellationToken) =>
        await db.MethodTotals.AsNoTracking().Where(methodTotal => methodTotal.SessionId == sessionId).ToListAsync(cancellationToken);

    // ----- ledger ---------------------------------------------------------------------------------------------------------------

    public async Task<IReadOnlyList<LedgerRow>> GetRowsAsync(Guid sessionId, CancellationToken cancellationToken) =>
        await db.Entries.AsNoTracking()
            .Where(item => item.SessionId == sessionId)
            .Select(item => new LedgerRow(item.Type, item.KindSnapshot, item.PaymentMethodId, item.Amount))
            .ToListAsync(cancellationToken);

    public void Add(CashSessionEntry entry) => db.Entries.Add(entry);

    // ----- movements ------------------------------------------------------------------------------------------------------------

    public void Add(CashMovement movement) => db.Movements.Add(movement);

    Task<CashMovement?> IMovementRepository.GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Movements.AsNoTracking().SingleOrDefaultAsync(movement => movement.Id == id, cancellationToken);

    public Task<CashMovement?> GetReversalAsync(Guid movementId, CancellationToken cancellationToken) =>
        db.Movements.AsNoTracking().SingleOrDefaultAsync(movement => movement.ReversesId == movementId, cancellationToken);

    public async Task<int> NextMovementNumberAsync(Guid sessionId, CancellationToken cancellationToken) =>
        await session.ExecuteScalarAsync<int>("SELECT coalesce(max(number), 0) + 1 FROM cash.cash_movements WHERE session_id = @sessionId", new { sessionId }, cancellationToken);

    public Task<CashMovementReason?> GetReasonAsync(string code, CancellationToken cancellationToken) =>
        db.MovementReasons.AsNoTracking().SingleOrDefaultAsync(row => row.Code == code, cancellationToken);

    // ----- payment methods ------------------------------------------------------------------------------------------------------

    public void Add(PaymentMethod method) => db.PaymentMethods.Add(method);

    public void Remove(PaymentMethod method) => db.PaymentMethods.Remove(method);

    Task<PaymentMethod?> IPaymentMethodRepository.GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.PaymentMethods.SingleOrDefaultAsync(paymentMethod => paymentMethod.Id == id, cancellationToken);

    public async Task<PaymentMethod?> LockMethodAsync(Guid id, CancellationToken cancellationToken) =>
        (await db.PaymentMethods
            .FromSqlInterpolated($"SELECT * FROM cash.payment_methods WHERE id = {id} FOR UPDATE")
            .AsTracking()
            .ToListAsync(cancellationToken)).SingleOrDefault();

    public Task<bool> CodeExistsAsync(string code, Guid? exceptId, CancellationToken cancellationToken) =>
        db.PaymentMethods.AnyAsync(paymentMethod => paymentMethod.Code == code && (exceptId == null || paymentMethod.Id != exceptId), cancellationToken);

    public async Task<IReadOnlyList<PaymentMethod>> ListAsync(bool? active, Guid? branchId, CancellationToken cancellationToken)
    {
        var query = db.PaymentMethods.AsNoTracking().AsQueryable();
        if (active is { } flag)
        {
            query = flag
                ? query.Where(item => item.Status == PaymentMethodStatus.Active)
                : query.Where(item => item.Status == PaymentMethodStatus.Inactive);
        }

        if (branchId is { } branch)
        {
            query = query.Where(item => item.BranchIds == null || item.BranchIds.Contains(branch));
        }

        return await query.OrderBy(item => item.SortOrder).ThenBy(item => item.Name).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PaymentMethod>> GetManyAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var list = ids.Distinct().ToArray();
        return list.Length == 0 ? [] : await db.PaymentMethods.AsNoTracking().Where(paymentMethod => list.Contains(paymentMethod.Id)).ToListAsync(cancellationToken);
    }

    public Task<PaymentMethod?> GetCashMethodAsync(CancellationToken cancellationToken) =>
        db.PaymentMethods.AsNoTracking()
            .Where(item => item.Kind == PaymentKind.Cash && item.Status == PaymentMethodStatus.Active)
            .OrderBy(item => item.SortOrder).ThenBy(item => item.Code)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<bool> IsUsedAsync(Guid methodId, CancellationToken cancellationToken) =>
        db.Entries.AnyAsync(entry => entry.PaymentMethodId == methodId, cancellationToken);

    public async Task<bool> HasHistoryAsync(Guid methodId, CancellationToken cancellationToken) =>
        await IsUsedAsync(methodId, cancellationToken)
        || await db.MethodTotals.AnyAsync(total => total.PaymentMethodId == methodId, cancellationToken)
        || await db.CashSessions.AnyAsync(cashSession => cashSession.ClosingCashMethodId == methodId, cancellationToken)
        || await session.ExecuteScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM cash.cash_sessions WHERE declared_method_counts @> jsonb_build_array(jsonb_build_object('MethodId', @methodId::text)))",
            new { methodId },
            cancellationToken);

    public Task<int> CountOtherActiveCashMethodsAsync(Guid exceptId, CancellationToken cancellationToken) =>
        db.PaymentMethods.CountAsync(paymentMethod => paymentMethod.Id != exceptId && paymentMethod.Kind == PaymentKind.Cash && paymentMethod.Status == PaymentMethodStatus.Active, cancellationToken);

    // ----- register settings ----------------------------------------------------------------------------------------------------

    public Task<RegisterCashSettings?> FindAsync(Guid registerId, CancellationToken cancellationToken) =>
        db.RegisterSettings.SingleOrDefaultAsync(registerSetting => registerSetting.Id == registerId, cancellationToken);

    public void Add(RegisterCashSettings settings) => db.RegisterSettings.Add(settings);

    // ----- unit of work ---------------------------------------------------------------------------------------------------------

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    public void SetExpectedVersion<TEntity>(TEntity entity, int expectedVersion)
        where TEntity : class, IVersioned =>
        db.SetExpectedVersion(entity, expectedVersion);

    public void DiscardChanges() => db.ChangeTracker.Clear();
}
