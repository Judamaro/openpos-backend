// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Contracts;

/// <summary>
/// Implemented by Sales: streams sales for Reporting (nightly rebuild and verification of the daily facts, and the live reading of today for the
/// dashboard). Reporting never reads the sales tables.
/// </summary>
public interface ISalesFactsSource
{
    /// <summary>
    /// Streams the sales that count on a day in <c>[fromUtc, toUtc)</c>, voided or not: by <c>completed_at</c>, except the sales made offline, which go by
    /// <c>issued_at</c> (OFF-04 RN-2).
    /// </summary>
    /// <param name="fromUtc">Inclusive start.</param>
    /// <param name="toUtc">Exclusive end.</param>
    /// <param name="branchIds">Only these branches, or null for all.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The sales, oldest first.</returns>
    IAsyncEnumerable<SaleFactRecord> StreamCompletedAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, IReadOnlyCollection<Guid>? branchIds = null, CancellationToken cancellationToken = default);

    /// <summary>Streams the sales voided in <c>[fromUtc, toUtc)</c> (whenever they were completed).</summary>
    /// <param name="fromUtc">Inclusive start.</param>
    /// <param name="toUtc">Exclusive end.</param>
    /// <param name="branchIds">Only these branches, or null for all.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The sales, oldest void first.</returns>
    IAsyncEnumerable<SaleFactRecord> StreamVoidedAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, IReadOnlyCollection<Guid>? branchIds = null, CancellationToken cancellationToken = default);
}
