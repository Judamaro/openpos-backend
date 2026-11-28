// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Dashboard;

/// <summary>A payment method in the mix of the period.</summary>
/// <param name="MethodId">The method.</param>
/// <param name="Method">The name of the method.</param>
/// <param name="Amount">Collected amount (refunds of voided sales excluded).</param>
/// <param name="Count">Number of payments.</param>
/// <param name="SharePct">Share of the total collected (<c>"62.50"</c>).</param>
public sealed record DashboardPaymentMixDto(Guid MethodId, string Method, [property: MoneyString] decimal Amount, int Count, string SharePct);
