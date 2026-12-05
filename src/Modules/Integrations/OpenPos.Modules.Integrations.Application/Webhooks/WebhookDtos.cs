// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Application.Webhooks;

/// <summary>A webhook subscription as returned by the API (never the secret).</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Url">URL events are posted to.</param>
/// <param name="Description">Description.</param>
/// <param name="EventTypes">Event types and patterns it receives.</param>
/// <param name="Status">ACTIVE, DISABLED or SUSPENDED.</param>
/// <param name="ConsecutiveFailures">Failed attempts in a row.</param>
/// <param name="OwnerPluginId">The plugin that owns it, if any.</param>
/// <param name="PreviousSecretExpiresAt">While a rotation overlaps, the instant the previous secret stops signing.</param>
/// <param name="CreatedAt">Instant it was created.</param>
/// <param name="UpdatedAt">Instant it was last changed.</param>
/// <param name="Version">Optimistic-concurrency version.</param>
public sealed record WebhookDto(
    Guid Id,
    string Url,
    string? Description,
    IReadOnlyList<string> EventTypes,
    string Status,
    int ConsecutiveFailures,
    string? OwnerPluginId,
    DateTimeOffset? PreviousSecretExpiresAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    int Version) : IVersioned;

/// <summary>A webhook subscription with its secret, returned once when it is created or when the secret is rotated.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Url">URL events are posted to.</param>
/// <param name="Description">Description.</param>
/// <param name="EventTypes">Event types and patterns it receives.</param>
/// <param name="Status">ACTIVE, DISABLED or SUSPENDED.</param>
/// <param name="ConsecutiveFailures">Failed attempts in a row.</param>
/// <param name="OwnerPluginId">The plugin that owns it, if any.</param>
/// <param name="PreviousSecretExpiresAt">While a rotation overlaps, the instant the previous secret stops signing.</param>
/// <param name="CreatedAt">Instant it was created.</param>
/// <param name="UpdatedAt">Instant it was last changed.</param>
/// <param name="Version">Optimistic-concurrency version.</param>
/// <param name="Secret">The signing secret (<c>whsec_...</c>); it cannot be read again.</param>
public sealed record WebhookWithSecretDto(
    Guid Id,
    string Url,
    string? Description,
    IReadOnlyList<string> EventTypes,
    string Status,
    int ConsecutiveFailures,
    string? OwnerPluginId,
    DateTimeOffset? PreviousSecretExpiresAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    int Version,
    string Secret) : IVersioned
{
    /// <summary>Adds the secret to a subscription.</summary>
    /// <param name="webhook">The subscription.</param>
    /// <param name="secret">The secret in clear.</param>
    /// <returns>The DTO with the secret.</returns>
    public static WebhookWithSecretDto From(WebhookDto webhook, string secret) =>
        new(
            webhook.Id,
            webhook.Url,
            webhook.Description,
            webhook.EventTypes,
            webhook.Status,
            webhook.ConsecutiveFailures,
            webhook.OwnerPluginId,
            webhook.PreviousSecretExpiresAt,
            webhook.CreatedAt,
            webhook.UpdatedAt,
            webhook.Version,
            secret);
}

/// <summary>One attempt to send a delivery.</summary>
/// <param name="Attempt">Number of the attempt, from 1.</param>
/// <param name="Status">SUCCEEDED or FAILED.</param>
/// <param name="StartedAt">Instant it started.</param>
/// <param name="ResponseCode">HTTP status of the response, if there was one.</param>
/// <param name="ResponseMs">Milliseconds until the response (or the failure).</param>
/// <param name="ResponseExcerpt">First 1024 bytes of the response.</param>
/// <param name="Error">What went wrong, if the attempt failed without a 2xx.</param>
public sealed record WebhookAttemptDto(int Attempt, string Status, DateTimeOffset StartedAt, int? ResponseCode, int? ResponseMs, string? ResponseExcerpt, string? Error);

/// <summary>A delivery of an event to a webhook.</summary>
/// <param name="Id">Identifier (<c>X-POS-Delivery-Id</c>).</param>
/// <param name="WebhookId">The subscription.</param>
/// <param name="EventId">The event (<c>X-POS-Event-Id</c>).</param>
/// <param name="EventType">Wire name of the event.</param>
/// <param name="EntityKey">Key that orders the deliveries of the subscription.</param>
/// <param name="OccurredAt">Instant of the event.</param>
/// <param name="Status">PENDING, RETRYING, SUCCEEDED, DEAD or CANCELLED.</param>
/// <param name="AttemptCount">Attempts made.</param>
/// <param name="NextAttemptAt">When the next attempt is due, while it is unfinished.</param>
/// <param name="LastResponseCode">HTTP status of the last attempt.</param>
/// <param name="LastError">Error of the last attempt.</param>
/// <param name="CompletedAt">Instant the delivery finished.</param>
/// <param name="CreatedAt">Instant it was queued.</param>
/// <param name="Attempts">The attempts made, oldest first.</param>
public sealed record WebhookDeliveryDto(
    Guid Id,
    Guid WebhookId,
    Guid EventId,
    string EventType,
    string EntityKey,
    DateTimeOffset OccurredAt,
    string Status,
    int AttemptCount,
    DateTimeOffset? NextAttemptAt,
    int? LastResponseCode,
    string? LastError,
    DateTimeOffset? CompletedAt,
    DateTimeOffset CreatedAt,
    IReadOnlyList<WebhookAttemptDto> Attempts);

/// <summary>An event type of the catalog.</summary>
/// <param name="Type">Wire name.</param>
/// <param name="SchemaVersion">Version of the payload schema.</param>
public sealed record EventTypeDto(string Type, int SchemaVersion);
