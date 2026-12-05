// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Application.Abstractions;

/// <summary>Persistence port of the webhook subscription aggregate.</summary>
public interface IWebhookRepository
{
    /// <summary>Tracks a new subscription.</summary>
    /// <param name="subscription">The subscription to insert.</param>
    void Add(WebhookSubscription subscription);

    /// <summary>Loads a subscription that was not deleted (tracked).</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The subscription, or null.</returns>
    Task<WebhookSubscription?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Takes <c>SELECT ... FOR UPDATE</c> on the row of a subscription that was not deleted and loads it (tracked), so edits queue up.</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The subscription, or null.</returns>
    Task<WebhookSubscription?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The number of subscriptions that were not deleted.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The count.</returns>
    Task<int> CountAsync(CancellationToken cancellationToken);

    /// <summary>Persists the tracked changes.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the changes are saved.</returns>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
