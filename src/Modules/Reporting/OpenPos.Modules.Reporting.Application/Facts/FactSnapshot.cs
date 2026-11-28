// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Facts;

/// <summary>The four facts tables over a range of days (what is stored, or what a rebuild computed).</summary>
/// <param name="Sales">Rows of <c>sales_daily_facts</c>.</param>
/// <param name="SalesVoids">Rows of <c>sales_void_facts</c>.</param>
/// <param name="Payments">Rows of <c>payments_daily_facts</c>.</param>
/// <param name="PaymentVoids">Rows of <c>payments_void_facts</c>.</param>
public sealed record FactSnapshot(
    IReadOnlyList<SalesDailyFact> Sales,
    IReadOnlyList<SalesVoidFact> SalesVoids,
    IReadOnlyList<PaymentDailyFact> Payments,
    IReadOnlyList<PaymentVoidFact> PaymentVoids);
