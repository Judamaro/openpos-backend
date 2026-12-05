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

/// <summary>Body of POST /plugins.</summary>
/// <param name="Id">The plugin id (<c>co.dian.einvoice</c>).</param>
/// <param name="Version">The version to install.</param>
/// <param name="SourceId">The registry source it comes from.</param>
/// <param name="BaseUrl">The URL of the service the administrator deployed.</param>
/// <param name="ApprovedPermissions">The permissions the administrator approves: exactly those the manifest requests.</param>
public sealed record InstallPluginRequest(string? Id, string? Version, Guid? SourceId, string? BaseUrl, IReadOnlyList<string>? ApprovedPermissions);

/// <summary>Body of POST /plugins/{id}/upgrade.</summary>
/// <param name="Version">The version to upgrade to.</param>
/// <param name="ApprovedPermissions">The permissions of the new version, approved.</param>
public sealed record UpgradePluginRequest(string? Version, IReadOnlyList<string>? ApprovedPermissions);

/// <summary>Body of POST /plugins/registry-sources.</summary>
/// <param name="Name">Display name.</param>
/// <param name="Url">URL of the JSON index (HTTPS).</param>
/// <param name="TrustedKeys">The ECDSA P-256 public keys (PEM) that sign the plugins of the registry.</param>
/// <param name="Enabled">Whether the source is used; defaults to true.</param>
public sealed record CreateRegistrySourceRequest(string? Name, string? Url, IReadOnlyList<string>? TrustedKeys, bool? Enabled);
