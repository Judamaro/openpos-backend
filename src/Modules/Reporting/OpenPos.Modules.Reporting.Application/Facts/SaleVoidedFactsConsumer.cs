// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Facts;

/// <summary>
/// Projects <c>sale.voided</c> into the void tables, keyed by the day of the sale and the day of the void, so reports can subtract the void on either
/// (<c>basis=sale_date</c> or <c>basis=accounting_date</c>, REP-01 RN-4).
/// </summary>
/// <param name="store">The facts store.</param>
/// <param name="settings">The business settings (time zone of the day cuts).</param>
/// <param name="catalog">The catalog (category of each variant).</param>
internal sealed class SaleVoidedFactsConsumer(IFactsStore store, IBusinessSettingsReader settings, ICatalogReader catalog) : IIntegrationEventHandler<SaleVoided>
{
    /// <inheritdoc />
    public async Task HandleAsync(IntegrationEventEnvelope<SaleVoided> envelope, CancellationToken cancellationToken)
    {
        var business = await settings.GetAsync(cancellationToken) ?? throw new InvalidOperationException("The business settings do not exist yet.");
        var calendar = BusinessCalendar.For(business.Timezone);
        var record = SaleFactProjector.From(envelope.Payload);
        var variants = await catalog.GetVariantsAsync([.. record.Lines.Select(line => line.VariantId).Distinct()], cancellationToken);
        var facts = SaleFactProjector.Project(record, calendar, variants.ToDictionary(pair => pair.Key, pair => pair.Value.CategoryId));
        var (sales, payments) = SaleFactProjector.ToVoid(facts, calendar.DayOf(envelope.Payload.VoidedAt));
        await store.AddVoidAsync(envelope.Payload.SaleId, sales, payments, cancellationToken);
    }
}
