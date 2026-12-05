// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Contracts.Events;

/// <summary>A webhook subscription was created.</summary>
/// <param name="WebhookId">The subscription.</param>
/// <param name="Url">Its URL.</param>
/// <param name="EventTypes">The event types and patterns it receives.</param>
[IntegrationEventType("webhook.created")]
public sealed record WebhookCreated(Guid WebhookId, string Url, IReadOnlyList<string> EventTypes) : IIntegrationEvent;

/// <summary>A webhook subscription was changed; <paramref name="ChangedFields"/> lists the wire names of the fields that changed (<c>status</c> among them for a switch on or off).</summary>
/// <param name="WebhookId">The subscription.</param>
/// <param name="ChangedFields">The fields that changed.</param>
[IntegrationEventType("webhook.updated")]
public sealed record WebhookUpdated(Guid WebhookId, IReadOnlyList<string> ChangedFields) : IIntegrationEvent;

/// <summary>A webhook subscription was deleted.</summary>
/// <param name="WebhookId">The subscription.</param>
[IntegrationEventType("webhook.deleted")]
public sealed record WebhookDeleted(Guid WebhookId) : IIntegrationEvent;

/// <summary>A webhook subscription was suspended after too many consecutive failed deliveries.</summary>
/// <param name="WebhookId">The subscription.</param>
/// <param name="Url">Its URL.</param>
/// <param name="ConsecutiveFailures">The failures in a row that suspended it.</param>
/// <param name="LastError">The last error, if any.</param>
[IntegrationEventType("webhook.suspended")]
public sealed record WebhookSuspended(Guid WebhookId, string Url, int ConsecutiveFailures, string? LastError) : IIntegrationEvent;

/// <summary>A plugin was installed.</summary>
/// <param name="PluginId">The plugin id.</param>
/// <param name="Version">The installed version.</param>
/// <param name="Permissions">The permissions the administrator approved.</param>
[IntegrationEventType("plugin.installed")]
public sealed record PluginInstalled(string PluginId, string Version, IReadOnlyList<string> Permissions) : IIntegrationEvent;

/// <summary>A plugin was switched on (or recovered from ERROR).</summary>
/// <param name="PluginId">The plugin id.</param>
[IntegrationEventType("plugin.enabled")]
public sealed record PluginEnabled(string PluginId) : IIntegrationEvent;

/// <summary>A plugin was switched off by the administrator.</summary>
/// <param name="PluginId">The plugin id.</param>
[IntegrationEventType("plugin.disabled")]
public sealed record PluginDisabled(string PluginId) : IIntegrationEvent;

/// <summary>A plugin was upgraded to another version.</summary>
/// <param name="PluginId">The plugin id.</param>
/// <param name="FromVersion">The previous version.</param>
/// <param name="ToVersion">The new version.</param>
/// <param name="Permissions">The permissions of the new version.</param>
[IntegrationEventType("plugin.upgraded")]
public sealed record PluginUpgraded(string PluginId, string FromVersion, string ToVersion, IReadOnlyList<string> Permissions) : IIntegrationEvent;

/// <summary>A plugin was uninstalled.</summary>
/// <param name="PluginId">The plugin id.</param>
/// <param name="Purge">Whether its settings and record were deleted too.</param>
[IntegrationEventType("plugin.uninstalled")]
public sealed record PluginUninstalled(string PluginId, bool Purge) : IIntegrationEvent;

/// <summary>A plugin went to ERROR: its subscription was suspended or a blocking hook timed out five times in a row.</summary>
/// <param name="PluginId">The plugin id.</param>
/// <param name="Reason">Why it failed.</param>
[IntegrationEventType("plugin.failed")]
public sealed record PluginFailed(string PluginId, string Reason) : IIntegrationEvent;
