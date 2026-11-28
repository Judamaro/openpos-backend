// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>Persistence port of tax rates.</summary>
public interface ITaxRateRepository
{
    /// <summary>Starts tracking a new rate.</summary>
    /// <param name="rate">The rate.</param>
    void Add(TaxRate rate);

    /// <summary>Marks a rate for deletion.</summary>
    /// <param name="rate">The rate.</param>
    void Remove(TaxRate rate);

    /// <summary>Gets a rate, tracked.</summary>
    /// <param name="id">The rate id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rate, or null when it does not exist.</returns>
    Task<TaxRate?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Lists every rate.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rates.</returns>
    Task<IReadOnlyList<TaxRate>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Tells whether a rate belongs to some profile.</summary>
    /// <param name="rateId">The rate id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>True when the rate is part of a profile.</returns>
    Task<bool> IsInAnyProfileAsync(Guid rateId, CancellationToken cancellationToken);
}
