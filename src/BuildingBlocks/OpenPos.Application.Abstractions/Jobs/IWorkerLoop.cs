// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Application.Abstractions.Jobs;

/// <summary>A loop the worker host runs continuously (like the outbox dispatcher): it drains work and sleeps when there is none.</summary>
public interface IWorkerLoop
{
    /// <summary>Gets the loop name, for logging.</summary>
    string Name { get; }

    /// <summary>Gets how long the loop sleeps after a pass that found nothing to do.</summary>
    TimeSpan IdleDelay { get; }

    /// <summary>Does one pass.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The number of items handled; zero makes the loop sleep.</returns>
    Task<int> RunOnceAsync(CancellationToken cancellationToken);
}
