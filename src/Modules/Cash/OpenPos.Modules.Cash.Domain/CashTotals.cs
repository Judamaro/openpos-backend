// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>The cash components of the expected amount (spec section 6).</summary>
/// <param name="OpeningFloat">The float the session opened with.</param>
/// <param name="CashSales">The cash sales, net of change.</param>
/// <param name="MovementsIn">The money put in the drawer.</param>
/// <param name="MovementsOut">The money taken out of the drawer.</param>
/// <param name="VaultDrops">The withdrawals to the vault.</param>
/// <param name="CashRefunds">The refunds paid in cash.</param>
/// <param name="CustomerCreditPayments">The payments received in cash on customer credit accounts (CLI-04).</param>
public sealed record CashTotals(decimal OpeningFloat, decimal CashSales, decimal MovementsIn, decimal MovementsOut, decimal VaultDrops, decimal CashRefunds, decimal CustomerCreditPayments = 0m)
{
    /// <summary>
    /// Gets <c>fondo + ventas en efectivo (netas de cambio) + abonos de clientes en efectivo + ingresos - retiros - reembolsos en efectivo</c>; vault
    /// drops are withdrawals.
    /// </summary>
    public decimal ExpectedCash => OpeningFloat + CashSales + CustomerCreditPayments + MovementsIn - MovementsOut - VaultDrops - CashRefunds;

    /// <summary>Gets the movements out plus the vault drops.</summary>
    public decimal TotalWithdrawals => MovementsOut + VaultDrops;
}
