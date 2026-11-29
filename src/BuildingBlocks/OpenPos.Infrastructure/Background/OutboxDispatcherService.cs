// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Background;

/// <summary>Worker loop that drains the outbox, sleeping <see cref="OutboxOptions.PollInterval"/> when idle.</summary>
/// <param name="processor">Delivers pending outbox events.</param>
/// <param name="options">Outbox settings; supplies the idle poll interval.</param>
/// <param name="logger">Logger of the loop.</param>
internal sealed class OutboxDispatcherService(IOutboxProcessor processor, IOptions<OutboxOptions> options, ILogger<OutboxDispatcherService> logger)
    : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Outbox dispatcher started");
        while (!stoppingToken.IsCancellationRequested)
        {
            var delivered = 0;
            try
            {
                delivered = await processor.ProcessPendingAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Outbox dispatch loop failed");
            }

            if (delivered == 0)
            {
                try
                {
                    await Task.Delay(options.Value.PollInterval, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }
}
