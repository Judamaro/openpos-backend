// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Domain;

/// <summary>Changes of a PATCH over a webhook subscription: a null field stays as it is, an empty description clears it.</summary>
/// <param name="Url">New URL.</param>
/// <param name="Description">New description.</param>
/// <param name="EventTypes">New event types.</param>
/// <param name="Status">New status: <c>ACTIVE</c> or <c>DISABLED</c>.</param>
public sealed record WebhookPatch(string? Url, string? Description, IReadOnlyList<string>? EventTypes, string? Status);
