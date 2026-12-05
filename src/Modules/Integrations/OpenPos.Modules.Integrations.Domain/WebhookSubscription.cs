// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Domain;

/// <summary>A webhook subscription (API-02): where to send which events, signed with its secret. Deleting it is logical.</summary>
public sealed class WebhookSubscription : AggregateRoot<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private WebhookSubscription()
    {
    }

    /// <summary>Gets the URL events are posted to.</summary>
    public string Url { get; private set; } = string.Empty;

    /// <summary>Gets the free-text description, if any.</summary>
    public string? Description { get; private set; }

    /// <summary>Gets the event types and patterns (<c>sale.completed</c>, <c>sale.*</c>, <c>*</c>) the subscription receives.</summary>
    public string[] EventTypes { get; private set; } = [];

    /// <summary>Gets the signing secret, encrypted.</summary>
    public string SecretEncrypted { get; private set; } = string.Empty;

    /// <summary>Gets the previous signing secret, encrypted, while a rotation overlaps.</summary>
    public string? PreviousSecretEncrypted { get; private set; }

    /// <summary>Gets the instant the previous secret stops signing.</summary>
    public DateTimeOffset? PreviousSecretExpiresAt { get; private set; }

    /// <summary>Gets the status.</summary>
    public WebhookStatus Status { get; private set; }

    /// <summary>Gets the failed attempts in a row.</summary>
    public int ConsecutiveFailures { get; private set; }

    /// <summary>Gets the plugin that owns the subscription, or null for one created by an administrator.</summary>
    public string? OwnerPluginId { get; private set; }

    /// <summary>Gets a value indicating whether a plugin owns the subscription.</summary>
    public bool IsPluginOwned => OwnerPluginId is not null;

    /// <summary>Gets the instant the subscription was deleted, or null.</summary>
    public DateTimeOffset? DeletedAt { get; private set; }

    /// <summary>Gets a value indicating whether the subscription was deleted.</summary>
    public bool IsDeleted => DeletedAt is not null;

    /// <summary>Creates an ACTIVE subscription.</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="url">URL (already checked against the URL rules).</param>
    /// <param name="description">Description, up to 200 characters.</param>
    /// <param name="eventTypes">Event types and patterns (1 to 100).</param>
    /// <param name="secretEncrypted">The signing secret, encrypted.</param>
    /// <returns>The subscription, or the first validation failure.</returns>
    public static Result<WebhookSubscription> Create(Guid id, string url, string? description, IReadOnlyList<string>? eventTypes, string secretEncrypted)
    {
        var subscription = new WebhookSubscription { Id = id, Status = WebhookStatus.Active, SecretEncrypted = secretEncrypted };
        var applied = subscription.Apply(new WebhookPatch(url, description, eventTypes ?? [], null), out _);
        return applied.IsFailure ? applied.Error : subscription;
    }

    /// <summary>Creates the ACTIVE subscription a plugin owns (API-03): administrators cannot edit, delete or rotate it through the webhooks API.</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="pluginId">The owner plugin.</param>
    /// <param name="url">The events URL of the plugin (base URL plus events path).</param>
    /// <param name="eventTypes">Event types and patterns of the manifest.</param>
    /// <param name="secretEncrypted">The signing secret of the plugin, encrypted.</param>
    /// <returns>The subscription, or the first validation failure.</returns>
    public static Result<WebhookSubscription> CreateForPlugin(Guid id, string pluginId, string url, IReadOnlyList<string> eventTypes, string secretEncrypted)
    {
        var created = Create(id, url, "Plugin " + pluginId, eventTypes, secretEncrypted);
        if (created.IsFailure)
        {
            return created;
        }

        created.Value.OwnerPluginId = pluginId;
        return created;
    }

    /// <summary>Normalizes a list of event types: trimmed, without blanks, no repeats.</summary>
    /// <param name="eventTypes">The types as sent.</param>
    /// <returns>The clean list, or null when it is empty or has too many entries or an entry too long.</returns>
    public static string[]? NormalizeEventTypes(IReadOnlyList<string>? eventTypes)
    {
        if (eventTypes is null)
        {
            return null;
        }

        var clean = eventTypes.Select(type => type?.Trim() ?? string.Empty).Distinct(StringComparer.Ordinal).ToArray();
        return clean.Length is 0 or > WebhookLimits.MaxEventTypes || clean.Any(type => type.Length is 0 or > WebhookLimits.MaxEventType) ? null : clean;
    }

    /// <summary>Applies a PATCH (a null field stays, an empty description clears it).</summary>
    /// <param name="patch">The requested changes.</param>
    /// <param name="changed">Receives the wire names of the fields that changed.</param>
    /// <returns>Success, or the first validation failure (nothing changes then).</returns>
    public Result Update(WebhookPatch patch, out IReadOnlyList<string> changed) => Apply(patch, out changed);

    /// <summary>Whether the subscription takes an event.</summary>
    /// <param name="eventType">The wire name of the event.</param>
    /// <returns>True when it is ACTIVE and a pattern selects the event.</returns>
    public bool Receives(string eventType) => Status == WebhookStatus.Active && !IsDeleted && EventTypePattern.MatchesAny(EventTypes, eventType);

    /// <summary>Replaces the secret; the old one keeps signing for 24 hours.</summary>
    /// <param name="newSecretEncrypted">The new secret, encrypted.</param>
    /// <param name="now">The current instant.</param>
    public void RotateSecret(string newSecretEncrypted, DateTimeOffset now)
    {
        PreviousSecretEncrypted = SecretEncrypted;
        PreviousSecretExpiresAt = now + WebhookLimits.SecretRotationOverlap;
        SecretEncrypted = newSecretEncrypted;
    }

    /// <summary>Marks the subscription deleted.</summary>
    /// <param name="now">The current instant.</param>
    public void Delete(DateTimeOffset now) => DeletedAt = now;

    private Result Apply(WebhookPatch patch, out IReadOnlyList<string> changed)
    {
        changed = [];
        var url = Url;
        if (patch.Url is not null)
        {
            url = patch.Url.Trim();
            if (url.Length is 0 or > WebhookLimits.MaxUrl)
            {
                return WebhookErrors.UrlInvalid(url.Length == 0 ? "is required" : $"must have at most {WebhookLimits.MaxUrl} characters");
            }
        }

        var description = Description;
        if (patch.Description is not null)
        {
            description = string.IsNullOrWhiteSpace(patch.Description) ? null : patch.Description.Trim();
            if (description?.Length > WebhookLimits.MaxDescription)
            {
                return WebhookErrors.DescriptionTooLong();
            }
        }

        var eventTypes = EventTypes;
        if (patch.EventTypes is not null)
        {
            var normalized = NormalizeEventTypes(patch.EventTypes);
            if (normalized is null)
            {
                return WebhookErrors.EventTypesInvalid();
            }

            eventTypes = normalized;
        }

        var status = Status;
        if (patch.Status is not null)
        {
            status = patch.Status.Trim().ToUpperInvariant() switch
            {
                "ACTIVE" => WebhookStatus.Active,
                "DISABLED" => WebhookStatus.Disabled,
                _ => (WebhookStatus)(-1),
            };
            if (!Enum.IsDefined(status))
            {
                return WebhookErrors.StatusInvalid();
            }
        }

        var fields = new List<string>();
        Track(fields, "url", Url, url);
        Track(fields, "description", Description, description);
        if (!EventTypes.SequenceEqual(eventTypes, StringComparer.Ordinal))
        {
            fields.Add("event_types");
        }

        Track(fields, "status", Status, status);

        if (status == WebhookStatus.Active && Status != WebhookStatus.Active)
        {
            ConsecutiveFailures = 0;
        }

        Url = url;
        Description = description;
        EventTypes = eventTypes;
        Status = status;
        changed = fields;
        return Result.Success();
    }

    private static void Track<T>(List<string> fields, string name, T before, T after)
    {
        if (!EqualityComparer<T>.Default.Equals(before, after))
        {
            fields.Add(name);
        }
    }
}
