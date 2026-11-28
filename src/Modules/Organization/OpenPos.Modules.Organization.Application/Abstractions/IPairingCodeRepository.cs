// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Abstractions;

/// <summary>Persistence port of the terminal pairing codes.</summary>
public interface IPairingCodeRepository
{
    /// <summary>Tracks a new pairing code.</summary>
    /// <param name="code">The code to insert.</param>
    void Add(TerminalPairingCode code);

    /// <summary>Atomically marks a valid (unused, unexpired) code as used and returns its register; null when invalid. Single use under concurrency.</summary>
    /// <param name="codeHash">Hash of the normalized code.</param>
    /// <param name="now">Current instant.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The register the code pairs to, or null when the code is not valid.</returns>
    Task<Guid?> TryConsumeAsync(string codeHash, DateTimeOffset now, CancellationToken cancellationToken);
}
