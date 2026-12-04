// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>
/// An immutable line of the cash ledger of a session. <see cref="Amount"/> is always positive; the type gives the direction. For CASH
/// payments it is the amount net of change (<c>tendered - change</c>, PAG-02 RN-2).
/// </summary>
public sealed class CashSessionEntry : Entity<Guid>
{
    /// <summary>The source type of the entries that come from a sale.</summary>
    public const string SaleSource = "SALE";

    /// <summary>The source type of the entries that come from a cash movement.</summary>
    public const string MovementSource = "MOVEMENT";

    /// <summary>The source type of the entries that come from a payment on a customer credit account.</summary>
    public const string CustomerCreditSource = "CUSTOMER_CREDIT";

    /// <summary>Required by Entity Framework Core.</summary>
    private CashSessionEntry()
    {
    }

    /// <summary>Gets the session the line belongs to.</summary>
    public Guid SessionId { get; private set; }

    /// <summary>Gets the kind of the line.</summary>
    public EntryType Type { get; private set; }

    /// <summary>Gets the payment method; <c>null</c> for drawer movements that are not tied to a configured method.</summary>
    public Guid? PaymentMethodId { get; private set; }

    /// <summary>Gets the kind of the payment method when the line was written.</summary>
    public PaymentKind KindSnapshot { get; private set; }

    /// <summary>Gets the positive amount.</summary>
    public decimal Amount { get; private set; }

    /// <summary>Gets the type of the source document (<see cref="SaleSource"/>, <see cref="MovementSource"/> or <see cref="CustomerCreditSource"/>).</summary>
    public string SourceType { get; private set; } = string.Empty;

    /// <summary>Gets the id of the source document.</summary>
    public Guid SourceId { get; private set; }

    /// <summary>Gets the position inside the source (the index of the payment in a sale), part of the idempotency key.</summary>
    public int Seq { get; private set; }

    /// <summary>Builds the line of a sale payment; for CASH it is net of change.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="saleId">The sale.</param>
    /// <param name="seq">The position of the payment inside the sale.</param>
    /// <param name="methodId">The payment method.</param>
    /// <param name="kind">The kind of the payment method.</param>
    /// <param name="amount">The amount of the payment.</param>
    /// <param name="tendered">The cash handed over, or <c>null</c>.</param>
    /// <param name="change">The change given back.</param>
    /// <returns>The line, or a validation error.</returns>
    public static Result<CashSessionEntry> ForSalePayment(Guid sessionId, Guid saleId, int seq, Guid methodId, PaymentKind kind, decimal amount, decimal? tendered, decimal change)
    {
        if (amount <= 0 || change < 0)
        {
            return CashSessionErrors.InvalidPaymentAmount();
        }

        var net = kind == PaymentKind.Cash && tendered is { } handed ? handed - change : amount;
        if (net <= 0)
        {
            return CashSessionErrors.TenderedLessThanAmount();
        }

        return Build(sessionId, EntryType.SalePayment, methodId, kind, net, EntrySourceSale(saleId), seq);
    }

    /// <summary>Builds the line of a payment on a customer credit account (CLI-04 RN-5).</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="paymentId">The credit payment (the source document).</param>
    /// <param name="methodId">The payment method.</param>
    /// <param name="kind">The kind of the payment method.</param>
    /// <param name="amount">The amount received.</param>
    /// <returns>The line, or a validation error.</returns>
    public static Result<CashSessionEntry> ForCustomerCreditPayment(Guid sessionId, Guid paymentId, Guid methodId, PaymentKind kind, decimal amount) =>
        amount <= 0
            ? CashSessionErrors.InvalidPaymentAmount()
            : Build(sessionId, EntryType.CustomerCreditPayment, methodId, kind, amount, (CustomerCreditSource, paymentId), 0);

    /// <summary>Builds the line of a sale refund.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="saleId">The sale.</param>
    /// <param name="seq">The position of the refund inside the sale.</param>
    /// <param name="methodId">The payment method.</param>
    /// <param name="kind">The kind of the payment method.</param>
    /// <param name="amount">The amount returned.</param>
    /// <returns>The line, or a validation error.</returns>
    public static Result<CashSessionEntry> ForSaleRefund(Guid sessionId, Guid saleId, int seq, Guid methodId, PaymentKind kind, decimal amount) =>
        amount <= 0
            ? CashSessionErrors.InvalidRefundAmount()
            : Build(sessionId, EntryType.SaleRefund, methodId, kind, amount, EntrySourceSale(saleId), seq);

    /// <summary>Builds the line of a cash movement.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="movementId">The movement.</param>
    /// <param name="type">The direction of the movement.</param>
    /// <param name="amount">The amount.</param>
    /// <param name="cashMethodId">The CASH payment method, or <c>null</c>.</param>
    /// <returns>The line.</returns>
    public static CashSessionEntry ForMovement(Guid sessionId, Guid movementId, MovementType type, decimal amount, Guid? cashMethodId) =>
        Build(sessionId, type == MovementType.In ? EntryType.MovementIn : EntryType.MovementOut, cashMethodId, PaymentKind.Cash, amount, (MovementSource, movementId), 0).Value;

    /// <summary>Builds the line of a withdrawal to the vault.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="movementId">The movement.</param>
    /// <param name="amount">The amount.</param>
    /// <param name="cashMethodId">The CASH payment method, or <c>null</c>.</param>
    /// <returns>The line.</returns>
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
