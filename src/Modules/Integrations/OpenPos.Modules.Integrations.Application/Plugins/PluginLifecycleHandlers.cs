// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Application.Plugins;

/// <summary>Handlers that change the state of an installed plugin: enable, disable and uninstall (API-03 RN-4 and RN-6).</summary>
/// <param name="plugins">Plugin repository.</param>
/// <param name="webhooks">Subscription repository.</param>
/// <param name="deliveries">Write side of the deliveries.</param>
/// <param name="serviceAccounts">Service account and API key of the plugin.</param>
/// <param name="notifier">Lifecycle notifications.</param>
/// <param name="events">Outbox publisher.</param>
/// <param name="audit">The audit log.</param>
/// <param name="clock">The clock.</param>
internal sealed class PluginLifecycleHandlers(
    IPluginRepository plugins,
    IWebhookRepository webhooks,
    IWebhookDeliveryStore deliveries,
    IServiceAccountProvisioning serviceAccounts,
    IPluginLifecycleNotifier notifier,
    IEventBus events,
    IAuditLog audit,
    IClock clock) :
    ICommandHandler<EnablePluginCommand, PluginDto>,
    ICommandHandler<DisablePluginCommand, PluginDto>,
    ICommandHandler<UninstallPluginCommand, Unit>
{
    /// <inheritdoc />
    public async Task<Result<PluginDto>> Handle(EnablePluginCommand command, CancellationToken cancellationToken)
    {
        var plugin = await plugins.GetForUpdateAsync(command.Id, cancellationToken);
        if (plugin is null)
        {
            return PluginErrors.NotFound();
        }

        if (!plugin.IsInstalled)
        {
            return PluginErrors.InvalidState("The plugin is uninstalled; install it again");
        }

        if (plugin.Status == PluginStatus.Active)
        {
            return PluginDto.From(plugin);
        }

        var enabled = await serviceAccounts.SetEnabledAsync(plugin.ServiceUserId!.Value, true, cancellationToken);
        if (enabled.IsFailure)
        {
            return enabled.Error;
        }

        await SetSubscriptionStatusAsync(plugin, "ACTIVE", cancellationToken);
        var previous = plugin.Status;
        plugin.Enable();
        await plugins.SaveChangesAsync(cancellationToken);
        await events.PublishAsync(new PluginEnabled(plugin.Id), cancellationToken: cancellationToken);
        await audit.RecordAsync(new AuditEntry("integrations.plugin.enabled", "plugin", plugin.Id, Before: new { status = previous.ToString().ToUpperInvariant() }), cancellationToken);
        notifier.Enqueue(new PluginNotice(plugin.Id, plugin.BaseUrl, plugin.SecretEncrypted, "enabled"));
        return PluginDto.From(plugin);
    }

    /// <inheritdoc />
    public async Task<Result<PluginDto>> Handle(DisablePluginCommand command, CancellationToken cancellationToken)
    {
        var plugin = await plugins.GetForUpdateAsync(command.Id, cancellationToken);
        if (plugin is null)
        {
            return PluginErrors.NotFound();
        }

        if (!plugin.IsInstalled)
        {
            return PluginErrors.InvalidState("The plugin is uninstalled; install it again");
        }

        if (plugin.Status == PluginStatus.Disabled)
        {
            return PluginDto.From(plugin);
        }

        var disabled = await serviceAccounts.SetEnabledAsync(plugin.ServiceUserId!.Value, false, cancellationToken);
        if (disabled.IsFailure)
        {
            return disabled.Error;
        }

        await SetSubscriptionStatusAsync(plugin, "DISABLED", cancellationToken);
        var previous = plugin.Status;
        plugin.Disable();
        await plugins.SaveChangesAsync(cancellationToken);
        await events.PublishAsync(new PluginDisabled(plugin.Id), cancellationToken: cancellationToken);
        await audit.RecordAsync(new AuditEntry("integrations.plugin.disabled", "plugin", plugin.Id, Before: new { status = previous.ToString().ToUpperInvariant() }), cancellationToken);
        notifier.Enqueue(new PluginNotice(plugin.Id, plugin.BaseUrl, plugin.SecretEncrypted, "disabled"));
        return PluginDto.From(plugin);
    }

    /// <inheritdoc />
    public async Task<Result<Unit>> Handle(UninstallPluginCommand command, CancellationToken cancellationToken)
    {
        var plugin = await plugins.GetForUpdateAsync(command.Id, cancellationToken);
        if (plugin is null)
        {
            return PluginErrors.NotFound();
        }

        if (!plugin.IsInstalled && !command.Purge)
        {
            return Unit.Value;
        }

        var wasInstalled = plugin.IsInstalled;
        var baseUrl = plugin.BaseUrl;
        var secret = plugin.SecretEncrypted;
        if (wasInstalled)
        {
            if (plugin.ApiKeyId is { } keyId)
            {
                var revoked = await serviceAccounts.RevokeApiKeyAsync(keyId, cancellationToken);
                if (revoked.IsFailure)
                {
                    return revoked.Error;
                }
            }

            var disabled = await serviceAccounts.SetEnabledAsync(plugin.ServiceUserId!.Value, false, cancellationToken);
            if (disabled.IsFailure)
            {
                return disabled.Error;
            }

            if (plugin.SubscriptionId is { } subscriptionId && await webhooks.GetForUpdateAsync(subscriptionId, cancellationToken) is { } subscription)
            {
                subscription.Delete(clock.UtcNow);
                await webhooks.SaveChangesAsync(cancellationToken);
                await deliveries.CancelPendingAsync(subscription.Id, clock.UtcNow, cancellationToken);
            }

            plugin.Uninstall();
        }

        if (command.Purge)
        {
            plugins.Remove(plugin);
        }

        await plugins.SaveChangesAsync(cancellationToken);
        await events.PublishAsync(new PluginUninstalled(plugin.Id, command.Purge), cancellationToken: cancellationToken);
        await audit.RecordAsync(new AuditEntry("integrations.plugin.uninstalled", "plugin", plugin.Id, Before: new { version = plugin.PluginVersion }, After: new { purge = command.Purge }), cancellationToken);
        if (wasInstalled)
        {
            notifier.Enqueue(new PluginNotice(plugin.Id, baseUrl, secret, "uninstalled", command.Purge));
        }

        return Unit.Value;
    }

    private async Task SetSubscriptionStatusAsync(Plugin plugin, string status, CancellationToken cancellationToken)
    {
        if (plugin.SubscriptionId is not { } subscriptionId || await webhooks.GetForUpdateAsync(subscriptionId, cancellationToken) is not { } subscription)
        {
            return;
        }

        subscription.Update(new WebhookPatch(null, null, null, status), out _);
        await webhooks.SaveChangesAsync(cancellationToken);
        if (status == "DISABLED")
        {
            await deliveries.CancelPendingAsync(subscription.Id, clock.UtcNow, cancellationToken);
        }
    }
}
