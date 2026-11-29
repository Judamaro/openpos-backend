// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>Method total written when the session closes (<c>cash_session_method_totals</c>).</summary>
public sealed class CashSessionMethodTotal
{
    /// <summary>Required by Entity Framework Core.</summary>
    private CashSessionMethodTotal()
    {
    }

    /// <summary>Gets the session.</summary>
    public Guid SessionId { get; private set; }

    /// <summary>Gets the payment method.</summary>
    public Guid PaymentMethodId { get; private set; }

    /// <summary>Gets the expected amount: payments minus refunds.</summary>
    public decimal ExpectedAmount { get; private set; }

    /// <summary>Gets the amount the cashier counted.</summary>
    public decimal CountedAmount { get; private set; }

    /// <summary>Gets counted minus expected.</summary>
    public decimal Difference { get; private set; }

    /// <summary>Builds the total of a method.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="methodId">The payment method.</param>
    /// <param name="expected">The expected amount.</param>
    /// <param name="counted">The counted amount.</param>
    /// <returns>The total.</returns>
    public static CashSessionMethodTotal Create(Guid sessionId, Guid methodId, decimal expected, decimal counted) =>
        new() { SessionId = sessionId, PaymentMethodId = methodId, ExpectedAmount = expected, CountedAmount = counted, Difference = counted - expected };
}
