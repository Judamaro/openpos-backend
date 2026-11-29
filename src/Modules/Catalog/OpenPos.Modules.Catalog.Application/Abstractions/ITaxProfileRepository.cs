// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>Persistence port of tax profiles.</summary>
public interface ITaxProfileRepository
{
    /// <summary>Starts tracking a new profile.</summary>
    /// <param name="profile">The profile.</param>
    void Add(TaxProfile profile);

    /// <summary>Marks a profile for deletion.</summary>
    /// <param name="profile">The profile.</param>
    void Remove(TaxProfile profile);

    /// <summary>Gets a profile with its rates, tracked.</summary>
    /// <param name="id">The profile id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The profile, or null when it does not exist.</returns>
    Task<TaxProfile?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Lists every profile.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The profiles.</returns>
    Task<IReadOnlyList<TaxProfile>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Gets the business default profile.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The default profile, or null when there is none.</returns>
    Task<TaxProfile?> GetDefaultAsync(CancellationToken cancellationToken);

    /// <summary>Clears the default flag of every profile but <paramref name="exceptId"/> (same transaction, before the new default is saved).</summary>
    /// <param name="exceptId">The profile that keeps its flag.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the flags are cleared.</returns>
    Task ClearDefaultExceptAsync(Guid exceptId, CancellationToken cancellationToken);

    /// <summary>True when a category or product points at the profile.</summary>
    /// <param name="profileId">The profile id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>True when the profile is in use.</returns>
    Task<bool> IsInUseAsync(Guid profileId, CancellationToken cancellationToken);

    /// <summary>Tells whether a profile exists.</summary>
    /// <param name="profileId">The profile id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>True when the profile exists.</returns>
    Task<bool> ExistsAsync(Guid profileId, CancellationToken cancellationToken);

    /// <summary>Tells whether a profile exists and is active.</summary>
    /// <param name="profileId">The profile id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>True when the profile exists and is active.</returns>
    Task<bool> IsActiveAsync(Guid profileId, CancellationToken cancellationToken);
}
