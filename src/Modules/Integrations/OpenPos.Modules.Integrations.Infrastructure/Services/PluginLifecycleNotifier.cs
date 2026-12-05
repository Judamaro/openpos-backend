// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Services;

/// <summary>Sends the lifecycle notifications (<c>POST {base_url}/pos/lifecycle</c>, signed): queued by the handlers, flushed by the endpoint after the commit. A plugin that does not answer is only logged.</summary>
/// <param name="caller">Makes the signed call.</param>
/// <param name="protector">Decrypts the signing secrets.</param>
/// <param name="logger">Logger of the notifier.</param>
internal sealed class PluginLifecycleNotifier(PluginCaller caller, ISecretProtector protector, ILogger<PluginLifecycleNotifier> logger) : IPluginLifecycleNotifier
{
    private readonly List<PluginNotice> _pending = [];

    /// <inheritdoc />
    public void Enqueue(PluginNotice notice) => _pending.Add(notice);

    /// <inheritdoc />
    public async Task FlushAsync(CancellationToken cancellationToken)
    {
        var notices = _pending.ToArray();
        _pending.Clear();
        foreach (var notice in notices)
        {
            try
            {
                var secret = protector.Unprotect(notice.SecretEncrypted);
                var body = notice.Purge is { } purge
                    ? JsonSerializer.Serialize(new { @event = notice.Event, purge })
                    : JsonSerializer.Serialize(new { @event = notice.Event });
                var outcome = await caller.PostAsync(notice.BaseUrl, PluginLimits.LifecyclePath, body, secret, Guid.CreateVersion7(), "plugin.lifecycle." + notice.Event, cancellationToken);
                if (!outcome.Success)
                {
                    logger.LogWarning("Lifecycle notice {Event} to plugin {PluginId} failed: {Error}", notice.Event, notice.PluginId, outcome.Error);
                }
            }
            catch (Exception exception) when (exception is InvalidOperationException or OperationCanceledException)
            {
                logger.LogWarning(exception, "Lifecycle notice {Event} to plugin {PluginId} was not sent", notice.Event, notice.PluginId);
            }
        }
    }
}
