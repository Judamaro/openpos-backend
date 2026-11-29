// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Abstractions;

/// <summary>Write-side persistence of API keys.</summary>
public interface IApiKeyRepository
{
    /// <summary>Starts tracking a new key.</summary>
    /// <param name="key">The key to add.</param>
    void Add(ApiKey key);

    /// <summary>Loads a key, tracked.</summary>
    /// <param name="id">The key identifier.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The key, or null when it does not exist.</returns>
    Task<ApiKey?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Lists keys, newest first.</summary>
    /// <param name="userId">Restricts the list to the keys of one service account, or null for all.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The keys.</returns>
    Task<IReadOnlyList<ApiKey>> ListAsync(Guid? userId, CancellationToken cancellationToken);
}
