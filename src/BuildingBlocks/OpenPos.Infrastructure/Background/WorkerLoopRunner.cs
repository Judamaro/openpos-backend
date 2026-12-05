// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Background;

/// <summary>Runs every registered <see cref="IWorkerLoop"/> in its own task, sleeping <see cref="IWorkerLoop.IdleDelay"/> when a pass finds nothing.</summary>
/// <param name="loops">The loops registered by the modules.</param>
/// <param name="logger">Logger of the runner.</param>
internal sealed class WorkerLoopRunner(IEnumerable<IWorkerLoop> loops, ILogger<WorkerLoopRunner> logger) : BackgroundService
{
    /// <inheritdoc />
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(loops.Select(loop => RunAsync(loop, stoppingToken)));

    private async Task RunAsync(IWorkerLoop loop, CancellationToken stoppingToken)
    {
        logger.LogInformation("Worker loop {Loop} started", loop.Name);
        while (!stoppingToken.IsCancellationRequested)
        {
            var handled = 0;
            try
            {
                handled = await loop.RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Worker loop {Loop} failed", loop.Name);
            }

            if (handled == 0)
            {
                try
                {
                    await Task.Delay(loop.IdleDelay, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }
}
