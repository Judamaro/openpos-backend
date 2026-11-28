// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Dashboard;

/// <summary>Cash differences of the sessions closed this week (Monday to now).</summary>
/// <param name="From">Monday of the week.</param>
/// <param name="Sessions">Closed sessions.</param>
/// <param name="SurplusTotal">Surpluses.</param>
/// <param name="ShortageTotal">Shortages (negative).</param>
/// <param name="Net">Net difference.</param>
/// <param name="OutOfToleranceSessions">Sessions out of tolerance.</param>
public sealed record DashboardCashDifferencesDto(
    DateOnly From,
    int Sessions,
    [property: MoneyString] decimal SurplusTotal,
    [property: MoneyString] decimal ShortageTotal,
    [property: MoneyString] decimal Net,
    int OutOfToleranceSessions);
