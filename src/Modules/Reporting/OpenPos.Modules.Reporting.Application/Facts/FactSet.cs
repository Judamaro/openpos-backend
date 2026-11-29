// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Facts;

/// <summary>The fact rows of one sale: the sales rows and the payments rows, all for the day of the sale.</summary>
/// <param name="Sales">One row per variant of the sale.</param>
/// <param name="Payments">One row per payment method of the sale.</param>
public sealed record FactSet(IReadOnlyList<SalesDailyFact> Sales, IReadOnlyList<PaymentDailyFact> Payments);
