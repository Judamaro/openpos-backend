// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Delivery;

/// <summary>The worker loop of the webhook deliveries: sends what is due and sleeps when nothing is.</summary>
/// <param name="processor">Sends the due deliveries.</param>
/// <param name="options">The module options; supplies the idle poll interval.</param>
internal sealed class WebhookDeliveryLoop(IWebhookDeliveryProcessor processor, IOptions<IntegrationsOptions> options) : IWorkerLoop
{
    /// <inheritdoc />
    public string Name => "integrations.webhook-deliveries";

    /// <inheritdoc />
    public TimeSpan IdleDelay => options.Value.DeliveryPollInterval;

    /// <inheritdoc />
    public Task<int> RunOnceAsync(CancellationToken cancellationToken) => processor.ProcessPendingAsync(cancellationToken);
}
