// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Consumers;

/// <summary>Takes the units of a voided sale out of the day it was sold (CAT-04 RN-3).</summary>
/// <param name="projector">The projector.</param>
internal sealed class VariantSalesVoidedConsumer(VariantSalesStatsProjector projector) : IIntegrationEventHandler<SaleVoided>
{
    /// <inheritdoc />
    public Task HandleAsync(IntegrationEventEnvelope<SaleVoided> envelope, CancellationToken cancellationToken) =>
        projector.ApplyAsync(
            DateOnly.FromDateTime((envelope.Payload.CompletedAt ?? envelope.Payload.VoidedAt).UtcDateTime),
            envelope.Payload.Lines.Where(line => !line.IsModifier).Select(line => (line.VariantId, line.Quantity)),
            -1,
            cancellationToken);
}
