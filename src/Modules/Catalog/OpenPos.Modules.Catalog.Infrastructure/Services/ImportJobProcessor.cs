// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenPos.Application.Abstractions.Jobs;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Catalog.Application.Abstractions;
using OpenPos.Modules.Catalog.Application.Imports;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Catalog.Infrastructure.Services;

/// <summary>
/// Work queue of CSV imports. The <c>catalog.import_jobs</c> table is the queue (no separate job table): a job waiting for validation is
/// UPLOADED, one waiting to be applied is APPLYING with no <c>claimed_at</c>. Claiming uses <c>FOR UPDATE SKIP LOCKED</c>, so several
/// workers never take the same job; a claim older than 30 minutes is considered abandoned and released.
/// </summary>
internal sealed class ImportJobProcessor(IServiceScopeFactory scopes, ILogger<ImportJobProcessor> logger) : IImportJobProcessor
{
    private static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(30);

    public async Task<int> ProcessPendingAsync(CancellationToken cancellationToken = default)
    {
        await ReleaseStaleClaimsAsync(cancellationToken);
        var handled = 0;
        while (await ClaimAsync(cancellationToken) is { } claim)
        {
            await ProcessAsync(claim, cancellationToken);
            handled++;
        }

        return handled;
    }

    private async Task ReleaseStaleClaimsAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<IDbSession>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
        var cutoff = DateTime.UtcNow - StaleAfter;
        await session.ExecuteAsync("UPDATE catalog.import_jobs SET status = 'UPLOADED', claimed_at = NULL WHERE status = 'VALIDATING' AND claimed_at < @cutoff", new { cutoff }, cancellationToken);
        await session.ExecuteAsync("UPDATE catalog.import_jobs SET claimed_at = NULL WHERE status = 'APPLYING' AND claimed_at < @cutoff", new { cutoff }, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<Claim?> ClaimAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<IDbSession>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
        var claim = await session.QuerySingleOrDefaultAsync<Claim>(
            """
            WITH next AS (
                SELECT id FROM catalog.import_jobs
                 WHERE status IN ('UPLOADED', 'APPLYING') AND claimed_at IS NULL
                 ORDER BY created_at, id
                 FOR UPDATE SKIP LOCKED
                 LIMIT 1)
            UPDATE catalog.import_jobs j
               SET claimed_at = now(), status = CASE WHEN j.status = 'UPLOADED' THEN 'VALIDATING' ELSE j.status END
              FROM next
             WHERE j.id = next.id
            RETURNING j.id AS Id, j.status AS Status, j.created_by AS CreatedBy
            """,
            cancellationToken: cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return claim;
    }

    private async Task ProcessAsync(Claim claim, CancellationToken cancellationToken)
    {
        var applying = claim.Status == "APPLYING";
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            if (claim.CreatedBy is { } user && scope.ServiceProvider.GetRequiredService<ICurrentActor>() is IActorImpersonation actor)
            {
                actor.ActAs(user, null);
            }

            var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
            Result result = applying
                ? (await dispatcher.Send(new ApplyImportJobWorkCommand(claim.Id), cancellationToken)).ToResult()
                : (await dispatcher.Send(new ValidateImportJobCommand(claim.Id), cancellationToken)).ToResult();
            if (result.IsFailure)
            {
                await MarkFailedAsync(claim.Id, result.Error.Detail ?? result.Error.Message, cancellationToken);
            }
            else
            {
                await ReleaseAsync(claim.Id, cancellationToken);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Import job {JobId} failed", claim.Id);
            await MarkFailedAsync(claim.Id, ex.GetBaseException().Message, cancellationToken);
        }
    }

    private async Task ReleaseAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<IDbSession>();
        await session.ExecuteAsync("UPDATE catalog.import_jobs SET claimed_at = NULL WHERE id = @id AND status = 'VALIDATED'", new { id }, cancellationToken);
    }

    private async Task MarkFailedAsync(Guid id, string reason, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<IDbSession>();
        await session.ExecuteAsync(
            "UPDATE catalog.import_jobs SET status = 'FAILED', failure_reason = @reason, finished_at = now() WHERE id = @id AND status IN ('VALIDATING', 'APPLYING')",
            new { id, reason = reason.Length > 500 ? reason[..500] : reason },
            cancellationToken);
    }

    private sealed record Claim(Guid Id, string Status, Guid? CreatedBy);
}

/// <summary>Worker job: polls the import queue every two seconds.</summary>
internal sealed class ImportJobsPollingJob(IImportJobProcessor processor) : IScheduledJob
{
    public string Name => "catalog.import-jobs";

    public JobSchedule Schedule => JobSchedule.Every(TimeSpan.FromSeconds(2));

    public async Task ExecuteAsync(CancellationToken cancellationToken) => await processor.ProcessPendingAsync(cancellationToken);
}
