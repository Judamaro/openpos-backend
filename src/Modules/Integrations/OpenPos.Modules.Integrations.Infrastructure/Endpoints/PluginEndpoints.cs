// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Endpoints;

/// <summary>Minimal API routes of the plugins and their registry sources (API-03).</summary>
internal static class PluginEndpoints
{
    /// <summary>Maps the <c>/plugins</c> routes.</summary>
    /// <param name="endpoints">The route builder.</param>
    public static void MapPluginEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var plugins = endpoints.MapGroup("/plugins").WithTags("Plugins");

        plugins.MapGet("/registry", async ([FromQuery(Name = "q")] string? q, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListRegistryQuery(q), ct)).ToHttpResult())
            .WithSummary("The plugin versions the enabled registry sources offer (q searches id, name and description), with the installed version and whether the running core is compatible")
            .WithErrorCodes(ErrorCodes.ProviderUnavailable)
            .RequirePermission(PermissionCodes.PluginsManage);

        plugins.MapGet("/registry-sources", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListRegistrySourcesQuery(), ct)).ToHttpResult(sources => Results.Ok(new { data = sources })))
            .WithSummary("The registry sources")
            .RequirePermission(PermissionCodes.PluginsManage);

        plugins.MapGet("/registry-sources/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetRegistrySourceQuery(id), ct)).ToHttpResult())
            .WithSummary("A registry source")
            .RequirePermission(PermissionCodes.PluginsManage);

        plugins.MapPost("/registry-sources", async (CreateRegistrySourceRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CreateRegistrySourceCommand(body.Name, body.Url, body.TrustedKeys, body.Enabled), ct))
                    .ToCreatedResult(source => $"/api/v1/plugins/registry-sources/{source.Id}"))
            .WithSummary("Adds a registry source: the URL of a JSON index (HTTPS, checked like a webhook URL) and the ECDSA P-256 public keys (PEM) that sign its plugins")
            .WithErrorCodes(ErrorCodes.WebhookUrlInvalid)
            .RequirePermission(PermissionCodes.PluginsManage);

        plugins.MapDelete("/registry-sources/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DeleteRegistrySourceCommand(id), ct)).ToHttpResult())
            .WithSummary("Removes a registry source that no installed plugin comes from")
            .RequirePermission(PermissionCodes.PluginsManage);

        plugins.MapGet("/", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListPluginsQuery(), ct)).ToHttpResult(list => Results.Ok(new { data = list })))
            .WithSummary("The plugins, with manifest, status and ui_extensions (uninstalled ones that kept their settings included)")
            .RequirePermission(PermissionCodes.PluginsManage);

        plugins.MapGet("/{id}", async (string id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetPluginQuery(id), ct)).ToHttpResult())
            .WithSummary("A plugin with its manifest, status and ui_extensions")
            .RequirePermission(PermissionCodes.PluginsManage);

        plugins.MapPost("/", async (InstallPluginRequest body, IDispatcher dispatcher, IPluginLifecycleNotifier notifier, CancellationToken ct) =>
            {
                var result = await dispatcher.Send(new InstallPluginCommand(body.Id, body.Version, body.SourceId, body.BaseUrl, body.ApprovedPermissions), ct);
                await NotifyAsync(result.IsSuccess, notifier, ct);
                return result.ToCreatedResult(plugin => $"/api/v1/plugins/{plugin.Id}");
            })
            .WithSummary("Installs a plugin version from a registry source; the response carries the api_key and the signing_secret, shown only once (PLUGIN_SIGNATURE_INVALID, PLUGIN_INCOMPATIBLE, PLUGIN_ALREADY_INSTALLED, PLUGIN_PERMISSION_DENIED, WEBHOOK_URL_INVALID, SECRETS_KEY_NOT_CONFIGURED)")
            .WithErrorCodes(ErrorCodes.PluginSignatureInvalid, ErrorCodes.PluginIncompatible, ErrorCodes.PluginAlreadyInstalled, ErrorCodes.PluginPermissionDenied, ErrorCodes.WebhookUrlInvalid, ErrorCodes.UnknownEventType, ErrorCodes.SecretsKeyNotConfigured, ErrorCodes.ProviderUnavailable)
            .RequirePermission(PermissionCodes.PluginsManage);

        plugins.MapPost("/{id}/enable", async (string id, IDispatcher dispatcher, IPluginLifecycleNotifier notifier, CancellationToken ct) =>
            {
                var result = await dispatcher.Send(new EnablePluginCommand(id), ct);
                await NotifyAsync(result.IsSuccess, notifier, ct);
                return result.ToHttpResult();
            })
            .WithSummary("Enables a plugin (also recovers it from ERROR): its service account works again and its subscription is reactivated")
            .WithErrorCodes(ErrorCodes.InvalidState)
            .RequirePermission(PermissionCodes.PluginsManage);

        plugins.MapPost("/{id}/disable", async (string id, IDispatcher dispatcher, IPluginLifecycleNotifier notifier, CancellationToken ct) =>
            {
                var result = await dispatcher.Send(new DisablePluginCommand(id), ct);
                await NotifyAsync(result.IsSuccess, notifier, ct);
                return result.ToHttpResult();
            })
            .WithSummary("Disables a plugin: its service account is disabled (its API key calls get 401) and its subscription stops receiving events")
            .WithErrorCodes(ErrorCodes.InvalidState)
            .RequirePermission(PermissionCodes.PluginsManage);

        plugins.MapPost("/{id}/upgrade", async (string id, UpgradePluginRequest body, IDispatcher dispatcher, IPluginLifecycleNotifier notifier, CancellationToken ct) =>
            {
                var result = await dispatcher.Send(new UpgradePluginCommand(id, body.Version, body.ApprovedPermissions), ct);
                await NotifyAsync(result.IsSuccess, notifier, ct);
                return result.ToHttpResult();
            })
            .WithSummary("Upgrades a plugin to another version of its source: same checks as the install, the role gets the permissions of the new version (approved_permissions must be exactly those) and the settings are validated against the new schema (PLUGIN_SETTINGS_INVALID)")
            .WithErrorCodes(ErrorCodes.PluginSignatureInvalid, ErrorCodes.PluginIncompatible, ErrorCodes.PluginPermissionDenied, ErrorCodes.PluginSettingsInvalid, ErrorCodes.InvalidState, ErrorCodes.SecretsKeyNotConfigured, ErrorCodes.ProviderUnavailable)
            .RequirePermission(PermissionCodes.PluginsManage);

        plugins.MapPost("/{id}/ping", async (string id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new PingPluginQuery(id), ct)).ToHttpResult())
            .WithSummary("Calls the Diagnostics.ping hook (non-blocking, 3 s limit) and returns the latency and the answer of the plugin, or TIMEOUT / FAILED")
            .WithErrorCodes(ErrorCodes.InvalidState)
            .RequirePermission(PermissionCodes.PluginsManage);

        plugins.MapDelete("/{id}", async (string id, [FromQuery(Name = "purge")] bool? purge, IDispatcher dispatcher, IPluginLifecycleNotifier notifier, CancellationToken ct) =>
            {
                var result = await dispatcher.Send(new UninstallPluginCommand(id, purge ?? false), ct);
                await NotifyAsync(result.IsSuccess, notifier, ct);
                return result.ToHttpResult();
            })
            .WithSummary("Uninstalls a plugin: revokes its API key, disables its account and deletes its subscription; the settings stay so a reinstall recovers them, unless purge=true")
            .RequirePermission(PermissionCodes.PluginsManage);

        plugins.MapGet("/{id}/settings", async (string id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetPluginSettingsQuery(id), ct)).ToHttpResult(settings => Results.Ok(settings.Body)))
            .WithSummary("The settings of a plugin; fields marked x-secret come back as null with <field>_set: true")
            .WithErrorCodes(ErrorCodes.SecretsKeyNotConfigured)
            .RequirePermission(PermissionCodes.PluginsManage);

        plugins.MapPut("/{id}/settings", async (string id, JsonObject body, ExpectedVersion version, IDispatcher dispatcher, IPluginLifecycleNotifier notifier, CancellationToken ct) =>
            {
                var result = await dispatcher.Send(new UpdatePluginSettingsCommand(id, version.Value, body), ct);
                await NotifyAsync(result.IsSuccess, notifier, ct);
                return result.ToHttpResult(settings => Results.Ok(settings.Body));
            })
            .WithSummary("Replaces the settings of a plugin, validated against its settings_schema (PLUGIN_SETTINGS_INVALID lists the errors by path) and stored encrypted; omitting a secret field keeps it; requires If-Match")
            .WithErrorCodes(ErrorCodes.PluginSettingsInvalid, ErrorCodes.InvalidState, ErrorCodes.SecretsKeyNotConfigured)
            .RequirePermission(PermissionCodes.PluginsManage)
            .WithIfMatch();
    }

    private static Task NotifyAsync(bool succeeded, IPluginLifecycleNotifier notifier, CancellationToken cancellationToken) =>
        succeeded ? notifier.FlushAsync(cancellationToken) : Task.CompletedTask;
}
