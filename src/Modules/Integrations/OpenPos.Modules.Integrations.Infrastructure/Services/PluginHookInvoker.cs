// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Services;

/// <summary>
/// Calls the hooks of the plugins (API-03 RN-8). It runs its own short transactions in scopes of its own, so the counter of consecutive timeouts
/// survives the failure of the core operation that called the hook (a blocking failure rolls that operation back).
/// </summary>
/// <param name="scopeFactory">Creates the scopes (and transactions) of the lookups and of the counters.</param>
/// <param name="caller">Makes the signed call.</param>
/// <param name="protector">Decrypts the signing secrets.</param>
/// <param name="clock">The clock.</param>
/// <param name="logger">Logger of the invoker.</param>
internal sealed class PluginHookInvoker(IServiceScopeFactory scopeFactory, PluginCaller caller, ISecretProtector protector, IClock clock, ILogger<PluginHookInvoker> logger) : IPluginHookInvoker
{
    /// <inheritdoc />
    public async Task<Result<HookResult>> InvokeAsync(string contract, string operation, string? payloadJson = null, string? pluginId = null, CancellationToken cancellationToken = default)
    {
        var candidate = await FindProviderAsync(contract, operation, pluginId, cancellationToken);
        if (candidate is null)
        {
            return HookResult.NoProvider;
        }

        var (plugin, hook) = candidate.Value;
        var callId = Guid.CreateVersion7();
        PluginCallOutcome outcome;
        try
        {
            if (!protector.IsConfigured)
            {
                throw new InvalidOperationException("Integrations:SecretsKey is not configured.");
            }

            var secret = protector.Unprotect(plugin.SecretEncrypted);
            var body = BuildBody(callId, plugin.Id, contract, operation, payloadJson);
            outcome = await caller.PostAsync(plugin.BaseUrl, $"/pos/hooks/{Uri.EscapeDataString(contract)}/{Uri.EscapeDataString(operation)}", body, secret, callId, $"hook.{contract}.{operation}", cancellationToken);
        }
        catch (InvalidOperationException exception)
        {
            outcome = new PluginCallOutcome(false, false, null, 0, null, exception.Message);
        }

        if (outcome.Success)
        {
            if (hook.Blocking)
            {
                await ResetTimeoutsAsync(plugin, cancellationToken);
            }

            return new HookResult(HookStatus.Succeeded, plugin.Id, outcome.LatencyMs, outcome.StatusCode, outcome.Body, null);
        }

        logger.LogWarning("Hook {Contract}.{Operation} of plugin {PluginId} failed ({Blocking}): {Error}", contract, operation, plugin.Id, hook.Blocking ? "blocking" : "non-blocking", outcome.Error);
        if (!hook.Blocking)
        {
            return new HookResult(outcome.TimedOut ? HookStatus.TimedOut : HookStatus.Failed, plugin.Id, outcome.LatencyMs, outcome.StatusCode, outcome.Body, outcome.Error);
        }

        if (outcome.TimedOut)
        {
            await CountTimeoutAsync(plugin, cancellationToken);
            return PluginErrors.HookTimeout(plugin.Id);
        }

        return PluginErrors.ProviderUnavailable(plugin.Id, outcome.Error ?? "no answer");
    }

    private static string BuildBody(Guid id, string pluginId, string contract, string operation, string? payloadJson)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("id", id);
            writer.WriteString("plugin_id", pluginId);
            writer.WriteString("contract", contract);
            writer.WriteString("operation", operation);
            writer.WritePropertyName("payload");
            writer.WriteRawValue(string.IsNullOrWhiteSpace(payloadJson) ? "{}" : payloadJson);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private async Task<(ProviderRow Plugin, HookOperation Hook)?> FindProviderAsync(string contract, string operation, string? pluginId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<IDbSession>();
        var rows = await session.QueryAsync<ProviderRow>(
            """
            SELECT id, base_url, secret_encrypted, CAST(manifest AS text) AS manifest, installed_at
            FROM integrations.plugins
            WHERE status = 'ACTIVE' AND (CAST(@pluginId AS text) IS NULL OR id = @pluginId)
            ORDER BY installed_at, id
            """,
            new { pluginId },
            cancellationToken);
        foreach (var row in rows)
        {
            var manifest = PluginManifestParser.Parse(row.Manifest);
            if (manifest.IsSuccess && manifest.Value.FindHook(contract, operation) is { } hook)
            {
                return (row, hook);
            }
        }

        return null;
    }

    // Both counters only touch the installation the hook was called on: an uninstall and reinstall in between has a new installed_at and its own counter.
    private async Task ResetTimeoutsAsync(ProviderRow plugin, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<IDbSession>();
        await session.ExecuteAsync(
            "UPDATE integrations.plugins SET consecutive_hook_timeouts = 0 WHERE id = @id AND installed_at = @installedAt AND consecutive_hook_timeouts <> 0",
            new { id = plugin.Id, installedAt = plugin.InstalledAt },
            cancellationToken);
    }

    private async Task CountTimeoutAsync(ProviderRow plugin, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<IDbSession>();
        await using var transaction = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().BeginAsync(cancellationToken: cancellationToken);
        var timeouts = await session.ExecuteScalarAsync<int?>(
            "UPDATE integrations.plugins SET consecutive_hook_timeouts = consecutive_hook_timeouts + 1 WHERE id = @id AND installed_at = @installedAt RETURNING consecutive_hook_timeouts",
            new { id = plugin.Id, installedAt = plugin.InstalledAt },
            cancellationToken);
        if (timeouts >= PluginLimits.ConsecutiveTimeoutsToFail)
        {
            await PluginFailures.FailAsync(scope.ServiceProvider, session, plugin.Id, $"{timeouts} blocking hook timeouts in a row", clock.UtcNow, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private sealed class ProviderRow
    {
        public string Id { get; set; } = string.Empty;

        public string BaseUrl { get; set; } = string.Empty;

        public string SecretEncrypted { get; set; } = string.Empty;

        public string Manifest { get; set; } = "{}";

        public DateTime InstalledAt { get; set; }
    }
}
