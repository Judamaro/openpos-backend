// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Application.Abstractions;

/// <summary>Sends the due webhook deliveries. Used by the worker loop and by the integration tests.</summary>
public interface IWebhookDeliveryProcessor
{
    /// <summary>Claims the deliveries that are due, sends them and records the attempts, repeating until none is due.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of attempts made.</returns>
    Task<int> ProcessPendingAsync(CancellationToken cancellationToken = default);
}
