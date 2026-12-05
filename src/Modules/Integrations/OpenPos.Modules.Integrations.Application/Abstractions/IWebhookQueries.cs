// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Application.Abstractions;

/// <summary>Read side of the webhooks and their deliveries (Dapper).</summary>
public interface IWebhookQueries
{
    /// <summary>Lists the subscriptions that were not deleted.</summary>
    /// <param name="status">Optional status (upper case).</param>
    /// <param name="limit">Page size.</param>
    /// <param name="cursor">Opaque cursor of the previous page.</param>
    /// <param name="sort">The <c>sort</c> query value, or null for the default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A page, or VALIDATION_FAILED for an invalid sort or cursor.</returns>
    Task<Result<CursorPage<WebhookDto>>> ListAsync(string? status, int limit, string? cursor, string? sort, CancellationToken cancellationToken);

    /// <summary>A subscription that was not deleted.</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The subscription, or null.</returns>
    Task<WebhookDto?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Lists the deliveries of a subscription, the most recent first, with their attempts.</summary>
    /// <param name="webhookId">The subscription.</param>
    /// <param name="status">Optional status (upper case).</param>
    /// <param name="eventType">Optional exact event type.</param>
    /// <param name="limit">Page size.</param>
    /// <param name="cursor">Opaque cursor of the previous page.</param>
    /// <param name="sort">The <c>sort</c> query value, or null for the default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A page, or VALIDATION_FAILED for an invalid sort or cursor.</returns>
    Task<Result<CursorPage<WebhookDeliveryDto>>> ListDeliveriesAsync(Guid webhookId, string? status, string? eventType, int limit, string? cursor, string? sort, CancellationToken cancellationToken);

    /// <summary>A delivery with its attempts.</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The delivery, or null.</returns>
    Task<WebhookDeliveryDto?> GetDeliveryAsync(Guid id, CancellationToken cancellationToken);
}
