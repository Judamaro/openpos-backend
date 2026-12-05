// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>Pure arithmetic of the expected cash and of the expected amount per payment method.</summary>
public static class ExpectedCashCalculator
{
    /// <summary>Adds the ledger up into the components of the expected cash.</summary>
    /// <param name="openingFloat">The float the session opened with.</param>
    /// <param name="rows">The ledger lines of the session.</param>
    /// <returns>The cash totals.</returns>
    public static CashTotals Totals(decimal openingFloat, IEnumerable<LedgerRow> rows)
    {
        decimal sales = 0, movementsIn = 0, movementsOut = 0, vault = 0, refunds = 0, creditPayments = 0;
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
                case EntryType.CustomerCreditPayment when row.Kind == PaymentKind.Cash:
                    creditPayments += row.Amount;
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

        return new CashTotals(openingFloat, sales, movementsIn, movementsOut, vault, refunds, creditPayments);
    }

    /// <summary>Per payment method other than CASH: payments (of sales and of customer credit accounts) minus refunds, ordered by method id.</summary>
    /// <param name="rows">The ledger lines of the session.</param>
    /// <returns>The expected amount of each non-cash method.</returns>
    public static IReadOnlyList<MethodExpected> ByMethod(IEnumerable<LedgerRow> rows) =>
        [
            .. rows
                .Where(row => row.Kind != PaymentKind.Cash && row.MethodId is not null && row.Type is EntryType.SalePayment or EntryType.SaleRefund or EntryType.CustomerCreditPayment)
                .GroupBy(row => (row.MethodId!.Value, row.Kind))
                .Select(group => new MethodExpected(
                    group.Key.Item1,
                    group.Key.Kind,
                    group.Sum(row => row.Type == EntryType.SaleRefund ? -row.Amount : row.Amount)))
                .OrderBy(expected => expected.MethodId),
        ];
}
