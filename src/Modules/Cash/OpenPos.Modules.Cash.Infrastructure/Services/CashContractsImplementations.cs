// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Cash.Contracts;
using OpenPos.Modules.Cash.Domain;
using OpenPos.Modules.Cash.Infrastructure.Persistence;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;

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

    public CashSessionInfo ToInfo() => new(
        Id,
        RegisterId,
        BranchId,
        Number,
        OpenedBy,
        Enum.Parse<CashSessionState>(Status, ignoreCase: true),
        AllowShared,
        new DateTimeOffset(DateTime.SpecifyKind(OpenedAt, DateTimeKind.Utc), TimeSpan.Zero));
}

/// <summary><see cref="ICashSessionGateway"/>: the session row is locked <c>FOR SHARE</c> in the caller's transaction.</summary>
internal sealed class CashSessionGateway(IDbSession session) : ICashSessionGateway
{
    private const string Columns = "id, register_id, branch_id, number, opened_by, status, allow_shared, opened_at";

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

        if (cashierId != info.OpenedBy && !(info.AllowShared && canUseSharedSessions))
        {
            return Error.From(ErrorCodes.Forbidden, detail: PermissionCodes.CashSessionUseShared);
        }

        return info;
    }
}

/// <summary><see cref="ICashLedger"/>: append-only lines in the caller's transaction, idempotent per sale.</summary>
internal sealed class CashLedgerService(CashDbContext db, IDbSession session) : ICashLedger
{
    public async Task<Result> RecordSalePaymentsAsync(Guid sessionId, Guid saleId, IReadOnlyList<SalePaymentEntry> payments, CancellationToken cancellationToken = default)
    {
        var open = await EnsureOpenAsync(sessionId, cancellationToken);
        if (open.IsFailure)
        {
            return open;
        }

        if (await AlreadyRecordedAsync(saleId, EntryType.SalePayment, cancellationToken))
        {
            return Result.Success();
        }

        for (var i = 0; i < payments.Count; i++)
        {
            var p = payments[i];
            var entry = CashSessionEntry.ForSalePayment(sessionId, saleId, i, p.MethodId, ToDomain(p.Kind), p.Amount, p.TenderedAmount, p.ChangeAmount);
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

        if (await AlreadyRecordedAsync(saleId, EntryType.SaleRefund, cancellationToken))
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

    private Task<bool> AlreadyRecordedAsync(Guid saleId, EntryType type, CancellationToken cancellationToken) =>
        db.Entries.AsNoTracking().AnyAsync(e => e.SourceType == CashSessionEntry.SaleSource && e.SourceId == saleId && e.Type == type, cancellationToken);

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

        var methods = await db.PaymentMethods.AsNoTracking().Where(m => list.Contains(m.Id)).ToListAsync(cancellationToken);
        return [.. methods.Select(ToInfo)];
    }

    public async Task<IReadOnlyList<PaymentMethodInfo>> GetByCodesAsync(IEnumerable<string> codes, CancellationToken cancellationToken = default)
    {
        var list = codes.Select(c => c.Trim().ToLowerInvariant()).Distinct().ToArray();
        if (list.Length == 0)
        {
            return [];
        }

        var methods = await db.PaymentMethods.AsNoTracking().Where(m => list.Contains(m.Code)).ToListAsync(cancellationToken);
        return [.. methods.Select(ToInfo)];
    }

    public async Task<IReadOnlyList<PaymentMethodInfo>> ListActiveAsync(Guid? branchId = null, CancellationToken cancellationToken = default)
    {
        var query = db.PaymentMethods.AsNoTracking().Where(m => m.Status == PaymentMethodStatus.Active);
        if (branchId is { } branch)
        {
            query = query.Where(m => m.BranchIds == null || m.BranchIds.Contains(branch));
        }

        var methods = await query.OrderBy(m => m.SortOrder).ThenBy(m => m.Name).ToListAsync(cancellationToken);
        return [.. methods.Select(ToInfo)];
    }

    private static PaymentMethodInfo ToInfo(PaymentMethod m) =>
        new(m.Id, m.Code, m.Name, Enum.Parse<PaymentMethodKind>(m.Kind.ToString()), m.RequiresReference, m.OpensDrawer, m.IsActive, m.BranchIds);
}
