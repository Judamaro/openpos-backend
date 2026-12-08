// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Facts;

/// <summary>Projects <c>sale.completed</c> into <c>sales_daily_facts</c> and <c>payments_daily_facts</c> (idempotent through the inbox).</summary>
/// <param name="store">The facts store.</param>
/// <param name="settings">The business settings (time zone of the day cuts).</param>
/// <param name="catalog">The catalog (category of each variant).</param>
internal sealed class SaleCompletedFactsConsumer(IFactsStore store, IBusinessSettingsReader settings, ICatalogReader catalog) : IIntegrationEventHandler<SaleCompleted>
{
    /// <inheritdoc />
    public async Task HandleAsync(IntegrationEventEnvelope<SaleCompleted> envelope, CancellationToken cancellationToken)
    {
        var business = await settings.GetAsync(cancellationToken) ?? throw new InvalidOperationException("The business settings do not exist yet.");
        var record = SaleFactProjector.From(envelope.Payload);
        var variants = await catalog.GetVariantsAsync([.. record.Lines.Select(line => line.VariantId).Distinct()], cancellationToken);
        var facts = SaleFactProjector.Project(record, BusinessCalendar.For(business.Timezone), variants.ToDictionary(pair => pair.Key, pair => pair.Value.CategoryId));
        await store.AddSaleAsync(envelope.Payload.SaleId, facts, cancellationToken);
    }
}
