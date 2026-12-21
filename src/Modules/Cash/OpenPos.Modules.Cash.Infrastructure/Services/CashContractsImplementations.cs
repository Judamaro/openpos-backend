// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Infrastructure.Services;

internal sealed class SessionGatewayRow
{
    public Guid Id { get; set; }

    public Guid RegisterId { get; set; }

    public Guid BranchId { get; set; }

    public long Number { get; set; }

    public Guid OpenedBy { get; set; }

    public string Status { get; set; } = string.Empty;

    public bool AllowShared { get; set; }

    public DateTime OpenedAt { get; set; }

    public Guid? HolderId { get; set; }

    public CashSessionInfo ToInfo() => new(
        Id,
        RegisterId,
        BranchId,
        Number,
        OpenedBy,
        Enum.Parse<CashSessionState>(Status, ignoreCase: true),
        AllowShared,
        new DateTimeOffset(DateTime.SpecifyKind(OpenedAt, DateTimeKind.Utc), TimeSpan.Zero),
        HolderId);
}

/// <summary><see cref="ICashSessionProbe"/>: a plain read in the caller's transaction.</summary>
internal sealed class CashSessionProbe(IDbSession session) : ICashSessionProbe
{
    public async Task<bool> HasActiveSessionAsync(Guid registerId, CancellationToken cancellationToken = default) =>
        await session.QueryFirstOrDefaultAsync<int?>(
            "SELECT 1 FROM cash.cash_sessions WHERE register_id = @registerId AND status IN ('OPEN', 'CLOSING') LIMIT 1",
            new { registerId },
            cancellationToken) is not null;
}

/// <summary><see cref="ICashSessionDirectory"/>: a plain read in the caller's transaction (uses the index of <c>opened_by, opened_at</c>).</summary>
internal sealed class CashSessionDirectory(IDbSession session) : ICashSessionDirectory
{
    public async Task<IReadOnlyList<Guid>> GetSessionIdsOpenedByAsync(Guid userId, DateTimeOffset? openedBefore, CancellationToken cancellationToken = default) =>
        [.. await session.QueryAsync<Guid>(
            """
            SELECT id FROM cash.cash_sessions
             WHERE opened_by = @userId
               AND (@openedBefore::timestamptz IS NULL OR opened_at < @openedBefore)
            """,
            new { userId, openedBefore = openedBefore?.UtcDateTime },
            cancellationToken)];
}

/// <summary><see cref="ICashSessionGateway"/>: the session row is locked <c>FOR SHARE</c> in the caller's transaction.</summary>
internal sealed class CashSessionGateway(IDbSession session) : ICashSessionGateway
{
    private const string Columns = "id, register_id, branch_id, number, opened_by, status, allow_shared, opened_at, holder_id";

    public async Task<CashSessionInfo?> GetOpenSessionForRegisterAsync(Guid registerId, CancellationToken cancellationToken = default)
    {
        var row = await session.QueryFirstOrDefaultAsync<SessionGatewayRow>(
            $"SELECT {Columns} FROM cash.cash_sessions WHERE register_id = @registerId AND status IN ('OPEN', 'CLOSING')",
            new { registerId },
            cancellationToken);
        return row?.ToInfo();
    }

    public async Task<CashSessionInfo?> GetSessionAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        var row = await session.QueryFirstOrDefaultAsync<SessionGatewayRow>(
            $"SELECT {Columns} FROM cash.cash_sessions WHERE id = @sessionId",
            new { sessionId },
            cancellationToken);
        return row?.ToInfo();
    }

    public async Task<Result<CashSessionInfo>> EnsureCanSellAsync(Guid sessionId, Guid cashierId, bool canUseSharedSessions, CancellationToken cancellationToken = default)
    {
        // FOR SHARE: sales in flight hold the row, so start-closing (FOR UPDATE) waits for them and a sale that comes after it sees CLOSING.
        var row = await session.QueryFirstOrDefaultAsync<SessionGatewayRow>(
            $"SELECT {Columns} FROM cash.cash_sessions WHERE id = @sessionId FOR SHARE",
            new { sessionId },
            cancellationToken);
        if (row is null)
        {
            return Error.From(ErrorCodes.NoOpenCashSession, detail: "The cash session does not exist");
        }

        var info = row.ToInfo();
        if (info.Status != CashSessionState.Open)
        {
            return Error.From(ErrorCodes.CashSessionClosed, detail: $"The cash session is {info.Status.ToString().ToUpperInvariant()}");
        }

        // Only its holder sells in a session (or anyone, when it is shared); a released one waits for someone to take it.
        if (info.HolderId is null)
        {
            return Error.From(ErrorCodes.Forbidden, detail: "CASH_SESSION_RELEASED");
        }

        if (cashierId != info.HolderId && !(info.AllowShared && canUseSharedSessions))
        {
            return Error.From(ErrorCodes.Forbidden, detail: PermissionCodes.CashSessionUseShared);
        }

        return info;
    }
}

/// <summary><see cref="ICashLedger"/>: append-only lines in the caller's transaction, idempotent per sale.</summary>
internal sealed class CashLedgerService(CashDbContext db, IDbSession session) : ICashLedger
{
    public async Task<Result> RecordSalePaymentsAsync(Guid sessionId, Guid saleId, IReadOnlyList<SalePaymentEntry> payments, int firstSequence = 0, CancellationToken cancellationToken = default)
    {
        var open = await EnsureOpenAsync(sessionId, cancellationToken);
        if (open.IsFailure)
        {
            return open;
        }

        if (await AlreadyRecordedAsync(saleId, EntryType.SalePayment, firstSequence, cancellationToken))
        {
            return Result.Success();
        }

        for (var i = 0; i < payments.Count; i++)
        {
            var p = payments[i];
            var entry = CashSessionEntry.ForSalePayment(sessionId, saleId, firstSequence + i, p.MethodId, ToDomain(p.Kind), p.Amount, p.TenderedAmount, p.ChangeAmount);
            if (entry.IsFailure)
            {
                db.ChangeTracker.Clear();
                return entry.Error;
            }

            db.Entries.Add(entry.Value);
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> RecordSaleRefundAsync(Guid currentOpenSessionId, Guid saleId, IReadOnlyList<SaleRefundEntry> refunds, CancellationToken cancellationToken = default)
    {
        var open = await EnsureOpenAsync(currentOpenSessionId, cancellationToken);
        if (open.IsFailure)
        {
            return open;
        }

        if (await AlreadyRecordedAsync(saleId, EntryType.SaleRefund, 0, cancellationToken))
        {
            return Result.Success();
        }

        for (var i = 0; i < refunds.Count; i++)
        {
            var r = refunds[i];
            var entry = CashSessionEntry.ForSaleRefund(currentOpenSessionId, saleId, i, r.MethodId, ToDomain(r.Kind), r.Amount);
            if (entry.IsFailure)
            {
                db.ChangeTracker.Clear();
                return entry.Error;
            }

            db.Entries.Add(entry.Value);
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> RecordCustomerCreditPaymentAsync(Guid sessionId, CustomerCreditPaymentEntry payment, CancellationToken cancellationToken = default)
    {
        var open = await EnsureOpenAsync(sessionId, cancellationToken);
        if (open.IsFailure)
        {
            return open;
        }

        var already = await db.Entries.AsNoTracking().AnyAsync(
            item => item.SourceType == CashSessionEntry.CustomerCreditSource && item.SourceId == payment.PaymentId && item.Type == EntryType.CustomerCreditPayment,
            cancellationToken);
        if (already)
        {
            return Result.Success();
        }

        var entry = CashSessionEntry.ForCustomerCreditPayment(sessionId, payment.PaymentId, payment.MethodId, ToDomain(payment.Kind), payment.Amount);
        if (entry.IsFailure)
        {
            return entry.Error;
        }

        db.Entries.Add(entry.Value);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    private async Task<Result> EnsureOpenAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var status = await session.QueryFirstOrDefaultAsync<string>("SELECT status FROM cash.cash_sessions WHERE id = @sessionId FOR SHARE", new { sessionId }, cancellationToken);
        return status switch
        {
            null => Error.From(ErrorCodes.NoOpenCashSession, detail: "The cash session does not exist"),
            "OPEN" => Result.Success(),
            _ => Error.From(ErrorCodes.CashSessionClosed, detail: $"The cash session is {status}"),
        };
    }

    private Task<bool> AlreadyRecordedAsync(Guid saleId, EntryType type, int sequence, CancellationToken cancellationToken) =>
        db.Entries.AsNoTracking().AnyAsync(item => item.SourceType == CashSessionEntry.SaleSource && item.SourceId == saleId && item.Type == type && item.Seq == sequence, cancellationToken);

    private static PaymentKind ToDomain(PaymentMethodKind kind) => Enum.Parse<PaymentKind>(kind.ToString());
}

/// <summary><see cref="IPaymentMethodCatalog"/> over the module's own table.</summary>
internal sealed class PaymentMethodCatalog(CashDbContext db) : IPaymentMethodCatalog
{
    public async Task<IReadOnlyList<PaymentMethodInfo>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
    {
        var list = ids.Distinct().ToArray();
        if (list.Length == 0)
        {
            return [];
        }

        var methods = await db.PaymentMethods.AsNoTracking().Where(paymentMethod => list.Contains(paymentMethod.Id)).ToListAsync(cancellationToken);
        return [.. methods.Select(ToInfo)];
    }

    public async Task<IReadOnlyList<PaymentMethodInfo>> GetByCodesAsync(IEnumerable<string> codes, CancellationToken cancellationToken = default)
    {
        var list = codes.Select(code => code.Trim().ToLowerInvariant()).Distinct().ToArray();
        if (list.Length == 0)
        {
            return [];
        }

        var methods = await db.PaymentMethods.AsNoTracking().Where(paymentMethod => list.Contains(paymentMethod.Code)).ToListAsync(cancellationToken);
        return [.. methods.Select(ToInfo)];
    }

    public async Task<IReadOnlyList<PaymentMethodInfo>> ListActiveAsync(Guid? branchId = null, CancellationToken cancellationToken = default)
    {
        var query = db.PaymentMethods.AsNoTracking().Where(paymentMethod => paymentMethod.Status == PaymentMethodStatus.Active);
        if (branchId is { } branch)
        {
            query = query.Where(item => item.BranchIds == null || item.BranchIds.Contains(branch));
        }

        var methods = await query.OrderBy(item => item.SortOrder).ThenBy(item => item.Name).ToListAsync(cancellationToken);
        return [.. methods.Select(ToInfo)];
    }

    private static PaymentMethodInfo ToInfo(PaymentMethod m) =>
        new(m.Id, m.Code, m.Name, Enum.Parse<PaymentMethodKind>(m.Kind.ToString()), m.RequiresReference, m.OpensDrawer, m.IsActive, m.BranchIds, m.PluginProvider);
}
