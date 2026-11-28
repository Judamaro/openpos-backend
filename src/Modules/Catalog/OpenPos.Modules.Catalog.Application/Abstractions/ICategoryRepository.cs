// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>Persistence port of categories.</summary>
public interface ICategoryRepository
{
    /// <summary>Starts tracking a new category.</summary>
    /// <param name="category">The category.</param>
    void Add(Category category);

    /// <summary>Gets a category, tracked.</summary>
    /// <param name="id">The category id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The category, or null when it does not exist.</returns>
    Task<Category?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Lists every category.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The categories.</returns>
    Task<IReadOnlyList<Category>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Tells whether a category has subcategories.</summary>
    /// <param name="id">The category id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>True when the category has children.</returns>
    Task<bool> HasChildrenAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Tells whether a category has active products.</summary>
    /// <param name="id">The category id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>True when the category has active products.</returns>
    Task<bool> HasActiveProductsAsync(Guid id, CancellationToken cancellationToken);
}
