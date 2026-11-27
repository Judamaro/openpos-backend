// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Cash.Domain;

public enum EntryType
{
    SalePayment,
    SaleRefund,
    MovementIn,
    MovementOut,
    VaultDrop,
}

/// <summary>
/// An immutable line of the cash ledger of a session. <see cref="Amount"/> is always positive; the type gives the direction. For CASH
/// payments it is the amount net of change (<c>tendered - change</c>, PAG-02 RN-2).
/// </summary>
public sealed class CashSessionEntry : Entity<Guid>
{
    private CashSessionEntry()
    {
    }

    public Guid SessionId { get; private set; }

    public EntryType Type { get; private set; }

    /// <summary>Null for drawer movements that are not tied to a configured method.</summary>
    public Guid? PaymentMethodId { get; private set; }

    public PaymentKind KindSnapshot { get; private set; }

    public decimal Amount { get; private set; }

    public string SourceType { get; private set; } = string.Empty;

    public Guid SourceId { get; private set; }

    /// <summary>Position inside the source (the index of the payment in a sale), part of the idempotency key.</summary>
    public int Seq { get; private set; }

    public const string SaleSource = "SALE";
    public const string MovementSource = "MOVEMENT";

    public static Result<CashSessionEntry> ForSalePayment(Guid sessionId, Guid saleId, int seq, Guid methodId, PaymentKind kind, decimal amount, decimal? tendered, decimal change)
    {
        if (amount <= 0 || change < 0)
        {
            return Error.Validation("payments", "amounts must be greater than zero and the change must not be negative", "invalid_amount");
        }

        var net = kind == PaymentKind.Cash && tendered is { } handed ? handed - change : amount;
        if (net <= 0)
        {
            return Error.From(ErrorCodes.TenderedLessThanAmount, detail: "the cash handed over does not cover the change");
        }

        return Build(sessionId, EntryType.SalePayment, methodId, kind, net, EntrySourceSale(saleId), seq);
    }

    public static Result<CashSessionEntry> ForSaleRefund(Guid sessionId, Guid saleId, int seq, Guid methodId, PaymentKind kind, decimal amount) =>
        amount <= 0
            ? Error.Validation("refunds", "amounts must be greater than zero", "invalid_amount")
            : Build(sessionId, EntryType.SaleRefund, methodId, kind, amount, EntrySourceSale(saleId), seq);

    public static CashSessionEntry ForMovement(Guid sessionId, Guid movementId, MovementType type, decimal amount, Guid? cashMethodId) =>
        Build(sessionId, type == MovementType.In ? EntryType.MovementIn : EntryType.MovementOut, cashMethodId, PaymentKind.Cash, amount, (MovementSource, movementId), 0).Value;

    public static CashSessionEntry ForVaultDrop(Guid sessionId, Guid movementId, decimal amount, Guid? cashMethodId) =>
        Build(sessionId, EntryType.VaultDrop, cashMethodId, PaymentKind.Cash, amount, (MovementSource, movementId), 0).Value;

    private static (string, Guid) EntrySourceSale(Guid saleId) => (SaleSource, saleId);

    private static Result<CashSessionEntry> Build(Guid sessionId, EntryType type, Guid? methodId, PaymentKind kind, decimal amount, (string Type, Guid Id) source, int seq) =>
        new CashSessionEntry
        {
            Id = Guid.CreateVersion7(),
            SessionId = sessionId,
            Type = type,
            PaymentMethodId = methodId,
            KindSnapshot = kind,
            Amount = amount,
            SourceType = source.Type,
            SourceId = source.Id,
            Seq = seq,
        };
}

/// <summary>One ledger line as the expected-cash arithmetic needs it.</summary>
public sealed record LedgerRow(EntryType Type, PaymentKind Kind, Guid? MethodId, decimal Amount);

/// <summary>The cash components of the expected amount (spec section 6).</summary>
public sealed record CashTotals(decimal OpeningFloat, decimal CashSales, decimal MovementsIn, decimal MovementsOut, decimal VaultDrops, decimal CashRefunds)
{
    /// <summary><c>fondo + ventas en efectivo (netas de cambio) + ingresos - retiros - reembolsos en efectivo</c>; vault drops are withdrawals.</summary>
    public decimal ExpectedCash => OpeningFloat + CashSales + MovementsIn - MovementsOut - VaultDrops - CashRefunds;

    public decimal TotalWithdrawals => MovementsOut + VaultDrops;
}

/// <summary>Expected amount of one non-cash payment method: sales minus refunds.</summary>
public sealed record MethodExpected(Guid MethodId, PaymentKind Kind, decimal Expected);

/// <summary>Pure arithmetic of the expected cash and of the expected amount per payment method.</summary>
public static class ExpectedCashCalculator
{
    public static CashTotals Totals(decimal openingFloat, IEnumerable<LedgerRow> rows)
    {
        decimal sales = 0, movementsIn = 0, movementsOut = 0, vault = 0, refunds = 0;
        foreach (var row in rows)
        {
            switch (row.Type)
            {
                case EntryType.SalePayment when row.Kind == PaymentKind.Cash:
                    sales += row.Amount;
                    break;
                case EntryType.SaleRefund when row.Kind == PaymentKind.Cash:
                    refunds += row.Amount;
                    break;
                case EntryType.MovementIn:
                    movementsIn += row.Amount;
                    break;
                case EntryType.MovementOut:
                    movementsOut += row.Amount;
                    break;
                case EntryType.VaultDrop:
                    vault += row.Amount;
                    break;
            }
        }

        return new CashTotals(openingFloat, sales, movementsIn, movementsOut, vault, refunds);
    }

    /// <summary>Per payment method other than CASH: payments minus refunds, ordered by method id.</summary>
    public static IReadOnlyList<MethodExpected> ByMethod(IEnumerable<LedgerRow> rows) =>
        [
            .. rows
                .Where(r => r.Kind != PaymentKind.Cash && r.MethodId is not null && r.Type is EntryType.SalePayment or EntryType.SaleRefund)
                .GroupBy(r => (r.MethodId!.Value, r.Kind))
                .Select(g => new MethodExpected(
                    g.Key.Item1,
                    g.Key.Kind,
                    g.Sum(r => r.Type == EntryType.SalePayment ? r.Amount : -r.Amount)))
                .OrderBy(m => m.MethodId),
        ];
}

/// <summary>Closing difference arithmetic (CAJ-02 RN-4).</summary>
public static class CashDifferencePolicy
{
    public static decimal Difference(decimal counted, decimal expected) => counted - expected;

    /// <summary>True when the absolute difference is strictly above the tolerance: a note and an approval are then required.</summary>
    public static bool IsOutOfTolerance(decimal difference, decimal tolerance) => Math.Abs(difference) > tolerance;
}
