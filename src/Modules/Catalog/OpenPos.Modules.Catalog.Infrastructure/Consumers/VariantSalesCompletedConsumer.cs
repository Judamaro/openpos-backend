// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Consumers;

/// <summary>Adds the units of a completed sale to the 30-day sales of each variant (CAT-04 RN-3).</summary>
/// <param name="projector">The projector.</param>
internal sealed class VariantSalesCompletedConsumer(VariantSalesStatsProjector projector) : IIntegrationEventHandler<SaleCompleted>
{
    /// <inheritdoc />
    public Task HandleAsync(IntegrationEventEnvelope<SaleCompleted> envelope, CancellationToken cancellationToken) =>
        projector.ApplyAsync(
            DateOnly.FromDateTime(envelope.Payload.CompletedAt.UtcDateTime),
            envelope.Payload.Lines.Where(line => !line.IsModifier).Select(line => (line.VariantId, line.Quantity)),
            1,
            cancellationToken);
}
