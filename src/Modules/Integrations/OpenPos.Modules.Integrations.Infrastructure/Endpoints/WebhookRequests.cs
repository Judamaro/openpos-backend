// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Endpoints;

/// <summary>Body of POST /webhooks.</summary>
/// <param name="Url">URL events are posted to (HTTPS, up to 2048 characters).</param>
/// <param name="Description">Description (up to 200 characters).</param>
/// <param name="EventTypes">Event types of the catalog, <c>prefix.*</c> patterns or <c>*</c> (1 to 100).</param>
public sealed record CreateWebhookRequest(string? Url, string? Description, IReadOnlyList<string>? EventTypes);

/// <summary>Body of PATCH /webhooks/{id}: a field that is not sent stays; an empty description clears it.</summary>
/// <param name="Url">New URL.</param>
/// <param name="Description">New description.</param>
/// <param name="EventTypes">New event types.</param>
/// <param name="Status">ACTIVE or DISABLED (ACTIVE reactivates a suspended webhook and resets its failure counter).</param>
public sealed record UpdateWebhookRequest(string? Url, string? Description, IReadOnlyList<string>? EventTypes, string? Status);
