// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Services;

/// <summary>Warns at startup when <c>Integrations:SecretsKey</c> is missing or malformed: webhooks cannot be created or rotated and their deliveries wait.</summary>
/// <param name="options">The module options.</param>
/// <param name="logger">The logger.</param>
internal sealed class SecretsKeyStartupCheck(IOptions<IntegrationsOptions> options, ILogger<SecretsKeyStartupCheck> logger) : IHostedService
{
    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (IntegrationsOptions.ParseKey(options.Value.SecretsKey) is null)
        {
            logger.LogWarning(
                "Integrations:SecretsKey is not set (or is not base64 of 32 bytes): webhooks cannot be created or rotated and their deliveries are held. Generate one with: openssl rand -base64 32");
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
