// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Contracts;

/// <summary>Implemented by Cash for the Reporting dashboard (REP-03): open registers and the cash differences of a period.</summary>
public interface ICashDashboardQuery
{
    /// <summary>The registers with an OPEN or CLOSING session.</summary>
    /// <param name="branchIds">Only these branches, or null for all.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The open registers.</returns>
    Task<IReadOnlyList<OpenRegisterInfo>> GetOpenRegistersAsync(IReadOnlyCollection<Guid>? branchIds, CancellationToken cancellationToken = default);

    /// <summary>The differences of the sessions closed in <c>[fromUtc, toUtc)</c>.</summary>
    /// <param name="fromUtc">Inclusive start.</param>
    /// <param name="toUtc">Exclusive end.</param>
    /// <param name="branchIds">Only these branches, or null for all.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The totals.</returns>
    Task<PeriodCashDifferences> GetDifferencesAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, IReadOnlyCollection<Guid>? branchIds, CancellationToken cancellationToken = default);
}
