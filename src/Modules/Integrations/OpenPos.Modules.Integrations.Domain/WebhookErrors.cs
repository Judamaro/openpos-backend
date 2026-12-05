// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Domain;

/// <summary>Catalog of the expected errors of the webhooks (the codes are those of the spec of API-02).</summary>
public static class WebhookErrors
{
    /// <summary>The webhook does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("Webhook not found");

    /// <summary>The delivery does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error DeliveryNotFound() => Error.NotFound("Delivery not found");

    /// <summary>The URL is not acceptable.</summary>
    /// <param name="reason">Why.</param>
    /// <returns>WEBHOOK_URL_INVALID on <c>url</c>.</returns>
    public static Error UrlInvalid(string reason) =>
        Error.From(ErrorCodes.WebhookUrlInvalid, detail: $"The URL {reason}", errors: [new FieldError("url", "invalid", reason)]);

    /// <summary>An event type is not in the catalog.</summary>
    /// <param name="type">The type or pattern.</param>
    /// <returns>UNKNOWN_EVENT_TYPE carrying the type in <c>errors[]</c>.</returns>
    public static Error UnknownEventType(string type) =>
        Error.From(ErrorCodes.UnknownEventType, detail: $"Unknown event type '{type}'", errors: [new FieldError("event_types", "unknown_event_type", type)]);

    /// <summary>The event types are missing or too many.</summary>
    /// <returns>VALIDATION_FAILED on <c>event_types</c>.</returns>
    public static Error EventTypesInvalid() =>
        Error.Validation("event_types", $"must have between 1 and {WebhookLimits.MaxEventTypes} event types of at most {WebhookLimits.MaxEventType} characters", "invalid");

    /// <summary>The description is too long.</summary>
    /// <returns>VALIDATION_FAILED on <c>description</c>.</returns>
    public static Error DescriptionTooLong() =>
        Error.Validation("description", $"must have at most {WebhookLimits.MaxDescription} characters", "too_long");

    /// <summary>The status is neither ACTIVE nor DISABLED.</summary>
    /// <returns>VALIDATION_FAILED on <c>status</c>.</returns>
    public static Error StatusInvalid() => Error.Validation("status", "must be ACTIVE or DISABLED", "invalid");

    /// <summary>The installation already has the most subscriptions.</summary>
    /// <returns>VALIDATION_FAILED.</returns>
    public static Error LimitReached() =>
        Error.Validation("webhooks", $"at most {WebhookLimits.MaxSubscriptions} webhooks are allowed", "limit_exceeded");

    /// <summary>The webhook is disabled or suspended.</summary>
    /// <returns>WEBHOOK_NOT_ACTIVE.</returns>
    public static Error NotActive() => Error.From(ErrorCodes.WebhookNotActive, detail: "The webhook is disabled or suspended");

    /// <summary>Another delivery of the same event to the same webhook has not finished.</summary>
    /// <returns>DELIVERY_IN_PROGRESS.</returns>
    public static Error DeliveryInProgress() => Error.From(ErrorCodes.DeliveryInProgress, detail: "Another delivery of this event to the webhook is still pending");

    /// <summary>Only a dead or succeeded delivery can be resent.</summary>
    /// <returns>VALIDATION_FAILED.</returns>
    public static Error NotRedeliverable() =>
        Error.Validation("delivery", "only a DEAD or SUCCEEDED delivery can be redelivered", "invalid_status");

    /// <summary>The secrets key is missing or invalid.</summary>
    /// <returns>SECRETS_KEY_NOT_CONFIGURED.</returns>
    public static Error SecretsKeyNotConfigured() =>
        Error.From(ErrorCodes.SecretsKeyNotConfigured, detail: "Integrations:SecretsKey is not configured (base64 of 32 bytes)");
}
