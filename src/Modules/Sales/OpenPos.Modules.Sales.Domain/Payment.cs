// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain;

/// <summary>
/// A payment of a sale (PAG-01): an entity of its own, tied to the cash session of the sale. It never holds card data, only a reference.
/// The method code, name and kind are snapshots, so a receipt never depends on the current catalog (TIC-03 RN-1).
/// </summary>
public sealed class Payment : Entity<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private Payment()
    {
    }

    /// <summary>Gets the sale identifier.</summary>
    public Guid SaleId { get; private set; }

    /// <summary>Gets the cash session identifier of the sale.</summary>
    public Guid CashSessionId { get; private set; }

    /// <summary>Gets the payment method identifier.</summary>
    public Guid MethodId { get; private set; }

    /// <summary>Gets the method code at the time of the sale.</summary>
    public string MethodCode { get; private set; } = string.Empty;

    /// <summary>Gets the method name at the time of the sale.</summary>
    public string MethodName { get; private set; } = string.Empty;

    /// <summary>Gets the kind snapshot.</summary>
    public PaymentKind Kind { get; private set; }

    /// <summary>Whether the method opened the cash drawer (snapshot).</summary>
    public bool OpensDrawer { get; private set; }

    /// <summary>Position inside the sale (the order the client sent them in).</summary>
    public int Position { get; private set; }

    /// <summary>The net amount applied to the sale (for CASH: tendered minus change).</summary>
    public decimal Amount { get; private set; }

    /// <summary>The money handed over, CASH only.</summary>
    public decimal? TenderedAmount { get; private set; }

    /// <summary>The change given back for this payment.</summary>
    public decimal ChangeAmount { get; private set; }

    /// <summary>Gets the reference.</summary>
    public string? Reference { get; private set; }

    /// <summary>Gets the optional card brand (PAG-05 RN-1).</summary>
    public CardBrand? CardBrand { get; private set; }

    /// <summary>Gets the optional last four digits of the card (PAG-05 RN-1).</summary>
    public string? Last4 { get; private set; }

    /// <summary>Gets the provider transaction identifier.</summary>
    public string? ProviderTransactionId { get; private set; }

    /// <summary>Gets the status.</summary>
    public PaymentStatus Status { get; private set; }

    /// <summary>Gets the proof asset identifier.</summary>
    public Guid? ProofAssetId { get; private set; }

    /// <summary>Creates a CAPTURED payment from a planned one.</summary>
    /// <param name="saleId">The sale.</param>
    /// <param name="cashSessionId">The cash session of the sale.</param>
    /// <param name="planned">The planned payment.</param>
    /// <param name="position">The position inside the sale.</param>
    /// <returns>The payment.</returns>
    public static Payment Create(Guid saleId, Guid cashSessionId, PlannedPayment planned, int position) =>
        new()
        {
            Id = planned.Input.Id ?? Guid.CreateVersion7(),
            SaleId = saleId,
            CashSessionId = cashSessionId,
            MethodId = planned.Input.MethodId,
            MethodCode = planned.Input.MethodCode,
            MethodName = planned.Input.MethodName,
            Kind = planned.Input.Kind,
            OpensDrawer = planned.Input.OpensDrawer,
            Position = position,
            Amount = planned.Amount,
            TenderedAmount = planned.TenderedAmount,
            ChangeAmount = planned.ChangeAmount,
            Reference = string.IsNullOrWhiteSpace(planned.Input.Reference) ? null : planned.Input.Reference.Trim(),
            CardBrand = planned.Input.CardBrand,
            Last4 = planned.Input.Last4,
            ProviderTransactionId = planned.Input.ProviderTransactionId,
            ProofAssetId = planned.Input.ProofAssetId,
            Status = PaymentStatus.Captured,
        };

    /// <summary>CAPTURED to REFUNDED when the sale is voided (POS-06 RN-4); the only update the table allows.</summary>
    /// <returns>Success, or an error when the payment was not captured.</returns>
    public Result Refund()
    {
        if (Status != PaymentStatus.Captured)
        {
            return SaleErrors.PaymentNotRefundable(Status);
        }

        Status = PaymentStatus.Refunded;
        return Result.Success();
    }
}
