// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Application.Plugins;

/// <summary>Handlers that bring a plugin version in: install (API-03 RN-2 and RN-3) and upgrade (RN-5).</summary>
/// <param name="plugins">Plugin repository.</param>
/// <param name="sources">Registry source repository.</param>
/// <param name="webhooks">Subscription repository.</param>
/// <param name="deliveries">Write side of the deliveries.</param>
/// <param name="resolver">Downloads and verifies the package.</param>
/// <param name="urlValidator">Checks the base URL.</param>
/// <param name="protector">Encrypts the secrets.</param>
/// <param name="serviceAccounts">Service account, role and API key of the plugin.</param>
/// <param name="settingsValidator">Validates stored settings against the new schema.</param>
/// <param name="notifier">Lifecycle notifications.</param>
/// <param name="events">Outbox publisher.</param>
/// <param name="audit">The audit log.</param>
/// <param name="clock">The clock.</param>
/// <param name="actor">The current actor.</param>
internal sealed class PluginInstallHandlers(
    IPluginRepository plugins,
    IPluginRegistrySourceRepository sources,
    IWebhookRepository webhooks,
    IWebhookDeliveryStore deliveries,
    PluginPackageResolver resolver,
    IWebhookUrlValidator urlValidator,
    ISecretProtector protector,
    IServiceAccountProvisioning serviceAccounts,
    IPluginSettingsValidator settingsValidator,
    IPluginLifecycleNotifier notifier,
    IEventBus events,
    IAuditLog audit,
    IClock clock,
    ICurrentActor actor) :
    ICommandHandler<InstallPluginCommand, InstalledPluginDto>,
    ICommandHandler<UpgradePluginCommand, PluginDto>
{
    /// <inheritdoc />
    public async Task<Result<InstalledPluginDto>> Handle(InstallPluginCommand command, CancellationToken cancellationToken)
    {
        var errors = new List<FieldError>();
        if (string.IsNullOrWhiteSpace(command.Id))
        {
            errors.Add(new FieldError("id", "required", "is required"));
        }

        if (string.IsNullOrWhiteSpace(command.Version))
        {
            errors.Add(new FieldError("version", "required", "is required"));
        }

        if (command.SourceId is null)
        {
            errors.Add(new FieldError("source_id", "required", "is required"));
        }

        if (string.IsNullOrWhiteSpace(command.BaseUrl))
        {
            errors.Add(new FieldError("base_url", "required", "is required"));
        }

        if (errors.Count > 0)
        {
            return Error.Validation(errors);
        }

        if (!protector.IsConfigured)
        {
            return WebhookErrors.SecretsKeyNotConfigured();
        }

        var id = command.Id!.Trim();
        var existing = await plugins.GetForUpdateAsync(id, cancellationToken);
        if (existing is { IsInstalled: true })
        {
            return PluginErrors.AlreadyInstalled();
        }

        var source = await sources.GetAsync(command.SourceId!.Value, cancellationToken);
        if (source is not { Enabled: true })
        {
            return PluginErrors.SourceNotFound();
        }

        var baseUrl = command.BaseUrl!.Trim().TrimEnd('/');
        var package = await resolver.ResolveAsync(source, id, command.Version!.Trim(), command.ApprovedPermissions, cancellationToken);
        if (package.IsFailure)
        {
            return package.Error;
        }

        var manifest = package.Value.Manifest;

        // Reinstalling keeps the settings of the earlier install: they must still fit the schema of the version being installed (purge to start clean).
        var storedSettings = existing is null ? Result.Success(new StoredSettings(null, false)) : CheckStoredSettings(existing, manifest);
        if (storedSettings.IsFailure)
        {
            return storedSettings.Error;
        }

        var checkedUrl = await CheckBaseUrlAsync(baseUrl, cancellationToken);
        if (checkedUrl.IsFailure)
        {
            return checkedUrl.Error;
        }

        var secret = WebhookSigner.GenerateSecret();
        var secretEncrypted = protector.Protect(secret);
        var account = await serviceAccounts.CreateAsync(id, manifest.Permissions, cancellationToken);
        if (account.IsFailure)
        {
            return account.Error;
        }

        var key = await serviceAccounts.IssueApiKeyAsync(account.Value.UserId, "plugin:" + id, cancellationToken);
        if (key.IsFailure)
        {
            return key.Error;
        }

        var subscription = await CreateSubscriptionAsync(id, baseUrl, manifest, secretEncrypted, cancellationToken);
        if (subscription.IsFailure)
        {
            return subscription.Error;
        }

        var now = clock.UtcNow;
        var plugin = existing;
        if (plugin is null)
        {
            plugin = Plugin.Install(manifest, package.Value.ManifestJson, package.Value.Signature, source.Id, baseUrl, secretEncrypted, account.Value.UserId, key.Value.KeyId, subscription.Value, now, actor.UserId);
            plugins.Add(plugin);
        }
        else
        {
            plugin.Reinstall(manifest, package.Value.ManifestJson, package.Value.Signature, source.Id, baseUrl, secretEncrypted, account.Value.UserId, key.Value.KeyId, subscription.Value, now, actor.UserId);
        }

        KeepSettings(plugin, storedSettings.Value);
        await plugins.SaveChangesAsync(cancellationToken);
        await events.PublishAsync(new PluginInstalled(id, manifest.Version, manifest.Permissions), cancellationToken: cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                "integrations.plugin.installed",
                "plugin",
                id,
                After: new { version = manifest.Version, source_id = source.Id, base_url = baseUrl, approved_permissions = manifest.Permissions.Order(StringComparer.Ordinal).ToList(), events = manifest.Events }),
            cancellationToken);
        notifier.Enqueue(new PluginNotice(id, baseUrl, secretEncrypted, "installed"));
        return new InstalledPluginDto(PluginDto.From(plugin), key.Value.Key, secret);
    }

    /// <inheritdoc />
    public async Task<Result<PluginDto>> Handle(UpgradePluginCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Version))
        {
            return Error.Validation("version", "is required", "required");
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

        var source = await sources.GetAsync(plugin.SourceId, cancellationToken);
        if (source is null)
        {
            return PluginErrors.SourceNotFound();
        }

        var package = await resolver.ResolveAsync(source, plugin.Id, command.Version.Trim(), command.ApprovedPermissions, cancellationToken);
        if (package.IsFailure)
        {
            return package.Error;
        }

        var manifest = package.Value.Manifest;
        var storedSettings = CheckStoredSettings(plugin, manifest);
        if (storedSettings.IsFailure)
        {
            return storedSettings.Error;
        }

        var previousVersion = plugin.PluginVersion;
        var permissions = await serviceAccounts.UpdatePermissionsAsync(plugin.ServiceUserId!.Value, manifest.Permissions, cancellationToken);
        if (permissions.IsFailure)
        {
            return permissions.Error;
        }

        var subscription = await SyncSubscriptionAsync(plugin, manifest, cancellationToken);
        if (subscription.IsFailure)
        {
            return subscription.Error;
        }

        plugin.Upgrade(manifest, package.Value.ManifestJson, package.Value.Signature, subscription.Value);
        KeepSettings(plugin, storedSettings.Value);
        await plugins.SaveChangesAsync(cancellationToken);
        await events.PublishAsync(new PluginUpgraded(plugin.Id, previousVersion, manifest.Version, manifest.Permissions), cancellationToken: cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                "integrations.plugin.upgraded",
                "plugin",
                plugin.Id,
                Before: new { version = previousVersion },
                After: new { version = manifest.Version, approved_permissions = manifest.Permissions.Order(StringComparer.Ordinal).ToList(), events = manifest.Events }),
            cancellationToken);
        notifier.Enqueue(new PluginNotice(plugin.Id, plugin.BaseUrl, plugin.SecretEncrypted, "upgraded"));
        return PluginDto.From(plugin);
    }

    // The stored settings that survive into the new manifest. A field that was x-secret and no longer is must not become readable: its value is
    // dropped before the settings are validated against the new schema (so a schema that now requires it refuses the change).
    private Result<StoredSettings> CheckStoredSettings(Plugin plugin, PluginManifest manifest)
    {
        if (plugin.SettingsEncrypted is null)
        {
            return new StoredSettings(null, false);
        }

        var stored = System.Text.Json.Nodes.JsonNode.Parse(protector.Unprotect(plugin.SettingsEncrypted)) as System.Text.Json.Nodes.JsonObject;
        if (stored is null)
        {
            return new StoredSettings(null, false);
        }

        var declassified = PluginManifestParser.Parse(plugin.Manifest) is { IsSuccess: true } current
            ? PluginSettingsSecrets.FieldsOf(current.Value.SettingsSchema).Except(PluginSettingsSecrets.FieldsOf(manifest.SettingsSchema)).ToList()
            : [];
        var changed = false;
        foreach (var field in declassified)
        {
            changed |= stored.Remove(field);
        }

        if (manifest.SettingsSchema is not null)
        {
            var problems = settingsValidator.Validate(manifest.SettingsSchema, stored);
            if (problems.Count > 0)
            {
                return PluginErrors.SettingsInvalid(problems);
            }
        }

        return new StoredSettings(stored, changed);
    }

    private void KeepSettings(Plugin plugin, StoredSettings settings)
    {
        if (settings is { Changed: true, Settings: not null })
        {
            plugin.SaveSettings(protector.Protect(settings.Settings.ToJsonString()));
        }
    }

    private sealed record StoredSettings(System.Text.Json.Nodes.JsonObject? Settings, bool Changed);

    private async Task<Result> CheckBaseUrlAsync(string baseUrl, CancellationToken cancellationToken)
    {
        var check = await urlValidator.ValidateAsync(baseUrl, cancellationToken);
        if (check.IsSuccess)
        {
            return check;
        }

        var reason = check.Error.Errors?.FirstOrDefault()?.Message ?? "is not acceptable";
        return Error.From(ErrorCodes.WebhookUrlInvalid, detail: $"The base URL {reason}", errors: [new FieldError("base_url", "invalid", reason)]);
    }

    private async Task<Result<Guid?>> CreateSubscriptionAsync(string pluginId, string baseUrl, PluginManifest manifest, string secretEncrypted, CancellationToken cancellationToken)
    {
        if (manifest.Events.Count == 0)
        {
            return Result<Guid?>.Success(null);
        }

        var created = WebhookSubscription.CreateForPlugin(Guid.CreateVersion7(), pluginId, baseUrl + manifest.EventsPath, manifest.Events, secretEncrypted);
        if (created.IsFailure)
        {
            return created.Error;
        }

        webhooks.Add(created.Value);
        await webhooks.SaveChangesAsync(cancellationToken);
        return Result<Guid?>.Success(created.Value.Id);
    }

    private async Task<Result<Guid?>> SyncSubscriptionAsync(Plugin plugin, PluginManifest manifest, CancellationToken cancellationToken)
    {
        var existing = plugin.SubscriptionId is { } subscriptionId ? await webhooks.GetForUpdateAsync(subscriptionId, cancellationToken) : null;
        if (manifest.Events.Count == 0)
        {
            if (existing is not null)
            {
                existing.Delete(clock.UtcNow);
                await webhooks.SaveChangesAsync(cancellationToken);
                await deliveries.CancelPendingAsync(existing.Id, clock.UtcNow, cancellationToken);
            }

            return Result<Guid?>.Success(null);
        }

        var url = plugin.BaseUrl + manifest.EventsPath;
        if (existing is null)
        {
            var created = await CreateSubscriptionAsync(plugin.Id, plugin.BaseUrl, manifest, plugin.SecretEncrypted, cancellationToken);
            if (created.IsSuccess && plugin.Status != PluginStatus.Active && created.Value is { } createdId && await webhooks.GetForUpdateAsync(createdId, cancellationToken) is { } fresh)
            {
                fresh.Update(new WebhookPatch(null, null, null, "DISABLED"), out _);
                await webhooks.SaveChangesAsync(cancellationToken);
            }

            return created;
        }

        var updated = existing.Update(new WebhookPatch(url, null, manifest.Events, null), out _);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        await webhooks.SaveChangesAsync(cancellationToken);
        return Result<Guid?>.Success(existing.Id);
    }
}
