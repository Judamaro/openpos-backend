// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Contracts;

/// <summary>Public API of the Platform module for small system flags. Writes join the current transaction.</summary>
public interface ISystemStateStore
{
    /// <summary>Reads a flag.</summary>
    /// <param name="key">The key of the flag, see <see cref="SystemStateKeys" />.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The value of the flag, or null when it was never written.</returns>
    Task<string?> GetAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Writes a flag, replacing any previous value.</summary>
    /// <param name="key">The key of the flag, see <see cref="SystemStateKeys" />.</param>
    /// <param name="value">The value to store.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>A task that completes when the flag is written.</returns>
    Task SetAsync(string key, string value, CancellationToken cancellationToken = default);
}
