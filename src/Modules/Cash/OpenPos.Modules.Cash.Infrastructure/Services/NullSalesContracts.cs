// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Modules.Sales.Contracts;

namespace OpenPos.Modules.Cash.Infrastructure.Services;

/// <summary>Registered with <c>TryAdd</c> until Sales (F5) provides the real probe: nothing blocks a closing.</summary>
internal sealed class NullSalesSessionProbe : ISalesSessionProbe
{
    public Task<BlockingSales> GetBlockingSalesAsync(Guid sessionId, CancellationToken cancellationToken = default) =>
        Task.FromResult(BlockingSales.None);
}

/// <summary>Registered with <c>TryAdd</c> until Sales (F5) provides the real query: no sales figures.</summary>
internal sealed class NullSalesSessionSummaryQuery : ISalesSessionSummaryQuery
{
    public Task<SalesSessionSummary> GetAsync(Guid sessionId, CancellationToken cancellationToken = default) =>
        Task.FromResult(SalesSessionSummary.Empty);

    public Task<IReadOnlyDictionary<Guid, SalesSessionSummary>> GetManyAsync(IReadOnlyCollection<Guid> sessionIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<Guid, SalesSessionSummary>>(sessionIds.ToDictionary(id => id, _ => SalesSessionSummary.Empty));
}
