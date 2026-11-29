// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Services;

/// <summary>Sales implementation of <see cref="ISalesFactsSource"/> (Reporting: nightly rebuild/verification and the live reading of today).</summary>
/// <param name="reader">The batched sale reader.</param>
internal sealed class SalesFactsSource(SaleFactReader reader) : ISalesFactsSource
{
    /// <inheritdoc />
    public IAsyncEnumerable<SaleFactRecord> StreamCompletedAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, IReadOnlyCollection<Guid>? branchIds = null, CancellationToken cancellationToken = default) =>
        reader.StreamAsync("completed_at", fromUtc, toUtc, branchIds, cancellationToken);

    /// <inheritdoc />
    public IAsyncEnumerable<SaleFactRecord> StreamVoidedAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, IReadOnlyCollection<Guid>? branchIds = null, CancellationToken cancellationToken = default) =>
        reader.StreamAsync("voided_at", fromUtc, toUtc, branchIds, cancellationToken);
}
