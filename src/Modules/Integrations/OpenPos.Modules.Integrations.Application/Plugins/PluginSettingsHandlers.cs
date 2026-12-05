// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Application.Plugins;

/// <summary>Handlers of the settings of a plugin (API-03 RN-7): stored encrypted, validated against the schema of the manifest, secret fields never returned.</summary>
/// <param name="plugins">Plugin repository.</param>
/// <param name="validator">Validates against the JSON Schema.</param>
/// <param name="protector">Encrypts the settings.</param>
/// <param name="notifier">Lifecycle notifications.</param>
/// <param name="audit">The audit log.</param>
internal sealed class PluginSettingsHandlers(
    IPluginRepository plugins,
    IPluginSettingsValidator validator,
    ISecretProtector protector,
    IPluginLifecycleNotifier notifier,
    IAuditLog audit) :
    IQueryHandler<GetPluginSettingsQuery, PluginSettingsResponse>,
    ICommandHandler<UpdatePluginSettingsCommand, PluginSettingsResponse>
{
    /// <inheritdoc />
    public async Task<Result<PluginSettingsResponse>> Handle(GetPluginSettingsQuery query, CancellationToken cancellationToken)
    {
        var plugin = await plugins.GetAsync(query.Id, cancellationToken);
        if (plugin is null)
        {
            return PluginErrors.NotFound();
        }

        if (plugin.SettingsEncrypted is not null && !protector.IsConfigured)
        {
            return WebhookErrors.SecretsKeyNotConfigured();
        }

        var stored = Load(plugin);
        return new PluginSettingsResponse(PluginSettingsSecrets.Mask(stored, SecretFieldsOf(plugin)), plugin.Version);
    }

    /// <inheritdoc />
    public async Task<Result<PluginSettingsResponse>> Handle(UpdatePluginSettingsCommand command, CancellationToken cancellationToken)
    {
        if (command.Settings is null)
        {
            return Error.Validation("settings", "must be a JSON object", "invalid");
        }

        if (!protector.IsConfigured)
        {
            return WebhookErrors.SecretsKeyNotConfigured();
        }

        var plugin = await plugins.GetForUpdateAsync(command.Id, cancellationToken);
        if (plugin is null)
        {
            return PluginErrors.NotFound();
        }

        if (!plugin.IsInstalled)
        {
            return PluginErrors.InvalidState("The plugin is uninstalled; install it again");
        }

        var version = plugin.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        var manifest = PluginManifestParser.Parse(plugin.Manifest).Value;
        var secretFields = PluginSettingsSecrets.FieldsOf(manifest.SettingsSchema);
        var merged = PluginSettingsSecrets.Merge(plugin.SettingsEncrypted is null ? null : Load(plugin), command.Settings, secretFields);
        if (manifest.SettingsSchema is not null)
        {
            var problems = validator.Validate(manifest.SettingsSchema, merged);
            if (problems.Count > 0)
            {
                return PluginErrors.SettingsInvalid(problems);
            }
        }

        plugin.SaveSettings(protector.Protect(merged.ToJsonString()));
        await plugins.SaveChangesAsync(cancellationToken);
        var masked = PluginSettingsSecrets.Mask(merged, secretFields);
        await audit.RecordAsync(new AuditEntry("integrations.plugin.settings_changed", "plugin", plugin.Id, After: new { settings = masked }), cancellationToken);
        notifier.Enqueue(new PluginNotice(plugin.Id, plugin.BaseUrl, plugin.SecretEncrypted, "settings_changed"));
        return new PluginSettingsResponse(masked, plugin.Version);
    }

    private static IReadOnlySet<string> SecretFieldsOf(Plugin plugin) =>
        PluginManifestParser.Parse(plugin.Manifest) is { IsSuccess: true } parsed ? PluginSettingsSecrets.FieldsOf(parsed.Value.SettingsSchema) : new HashSet<string>();

    private JsonObject Load(Plugin plugin) =>
        plugin.SettingsEncrypted is null ? new JsonObject() : JsonNode.Parse(protector.Unprotect(plugin.SettingsEncrypted)) as JsonObject ?? new JsonObject();
}
