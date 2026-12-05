// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Application.Plugins;

/// <summary>POST /plugins: installs a plugin version from a registry source.</summary>
/// <param name="Id">The plugin id.</param>
/// <param name="Version">The version to install.</param>
/// <param name="SourceId">The registry source.</param>
/// <param name="BaseUrl">The URL of the service the administrator deployed.</param>
/// <param name="ApprovedPermissions">The permissions the administrator approves: exactly those of the manifest.</param>
[Audited(PermissionCodes.PluginsManage)]
public sealed record InstallPluginCommand(string? Id, string? Version, Guid? SourceId, string? BaseUrl, IReadOnlyList<string>? ApprovedPermissions) : ICommand<InstalledPluginDto>;

/// <summary>POST /plugins/{id}/enable.</summary>
/// <param name="Id">The plugin id.</param>
[Audited(PermissionCodes.PluginsManage)]
public sealed record EnablePluginCommand(string Id) : ICommand<PluginDto>;

/// <summary>POST /plugins/{id}/disable.</summary>
/// <param name="Id">The plugin id.</param>
[Audited(PermissionCodes.PluginsManage)]
public sealed record DisablePluginCommand(string Id) : ICommand<PluginDto>;

/// <summary>POST /plugins/{id}/upgrade.</summary>
/// <param name="Id">The plugin id.</param>
/// <param name="Version">The version to upgrade to.</param>
/// <param name="ApprovedPermissions">The permissions of the new version, approved.</param>
[Audited(PermissionCodes.PluginsManage)]
public sealed record UpgradePluginCommand(string Id, string? Version, IReadOnlyList<string>? ApprovedPermissions) : ICommand<PluginDto>;

/// <summary>DELETE /plugins/{id}.</summary>
/// <param name="Id">The plugin id.</param>
/// <param name="Purge">Whether to delete the settings and the record too.</param>
[Audited(PermissionCodes.PluginsManage)]
public sealed record UninstallPluginCommand(string Id, bool Purge) : ICommand;

/// <summary>PUT /plugins/{id}/settings.</summary>
/// <param name="Id">The plugin id.</param>
/// <param name="ExpectedVersion">Version from <c>If-Match</c>.</param>
/// <param name="Settings">The settings.</param>
[Audited(PermissionCodes.PluginsManage)]
public sealed record UpdatePluginSettingsCommand(string Id, int ExpectedVersion, JsonObject? Settings) : ICommand<PluginSettingsResponse>;

/// <summary>POST /plugins/registry-sources.</summary>
/// <param name="Name">Display name.</param>
/// <param name="Url">URL of the index.</param>
/// <param name="TrustedKeys">Trusted ECDSA P-256 public keys (PEM).</param>
/// <param name="Enabled">Whether the source is used; defaults to true.</param>
[Audited(PermissionCodes.PluginsManage)]
public sealed record CreateRegistrySourceCommand(string? Name, string? Url, IReadOnlyList<string>? TrustedKeys, bool? Enabled) : ICommand<PluginRegistrySourceDto>;

/// <summary>DELETE /plugins/registry-sources/{id}.</summary>
/// <param name="Id">The source.</param>
[Audited(PermissionCodes.PluginsManage)]
public sealed record DeleteRegistrySourceCommand(Guid Id) : ICommand;

/// <summary>GET /plugins.</summary>
public sealed record ListPluginsQuery : IQuery<IReadOnlyList<PluginDto>>;

/// <summary>GET /plugins/{id}.</summary>
/// <param name="Id">The plugin id.</param>
public sealed record GetPluginQuery(string Id) : IQuery<PluginDto>;

/// <summary>GET /plugins/{id}/settings.</summary>
/// <param name="Id">The plugin id.</param>
public sealed record GetPluginSettingsQuery(string Id) : IQuery<PluginSettingsResponse>;

/// <summary>POST /plugins/{id}/ping: calls the <c>Diagnostics.ping</c> hook.</summary>
/// <param name="Id">The plugin id.</param>
public sealed record PingPluginQuery(string Id) : IQuery<PluginPingDto>;

/// <summary>GET /plugins/registry.</summary>
/// <param name="Q">Optional text to look for in the id, name and description.</param>
public sealed record ListRegistryQuery(string? Q) : IQuery<RegistryListDto>;

/// <summary>GET /plugins/registry-sources.</summary>
public sealed record ListRegistrySourcesQuery : IQuery<IReadOnlyList<PluginRegistrySourceDto>>;

/// <summary>GET /plugins/registry-sources/{id}.</summary>
/// <param name="Id">The source.</param>
public sealed record GetRegistrySourceQuery(Guid Id) : IQuery<PluginRegistrySourceDto>;
