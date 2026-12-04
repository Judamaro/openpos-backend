// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>What a modifier option needs to know about the variant it wants to consume.</summary>
/// <param name="VariantId">The variant.</param>
/// <param name="TrackStock">Whether its product tracks stock.</param>
/// <param name="ProductHasModifierGroups">Whether its product has modifier groups assigned.</param>
public sealed record ConsumableVariant(Guid VariantId, bool TrackStock, bool ProductHasModifierGroups);

/// <summary>Persistence port of the modifier groups and their assignment to products (CAT-05).</summary>
public interface IModifierGroupRepository
{
    /// <summary>Starts tracking a new group with its options.</summary>
    /// <param name="group">The group.</param>
    void Add(ModifierGroup group);

    /// <summary>Starts tracking options added to a group that already exists.</summary>
    /// <param name="options">The options.</param>
    void AddOptions(IEnumerable<ModifierOption> options);

    /// <summary>Starts tracking new assignments.</summary>
    /// <param name="assignments">The assignments.</param>
    void AddAssignments(IEnumerable<ProductModifierGroup> assignments);

    /// <summary>Removes assignments.</summary>
    /// <param name="assignments">The assignments.</param>
    void RemoveAssignments(IEnumerable<ProductModifierGroup> assignments);

    /// <summary>Gets a group with its options.</summary>
    /// <param name="id">The group.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tracked group, or null.</returns>
    Task<ModifierGroup?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Gets several groups with their options.</summary>
    /// <param name="ids">The groups.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The groups that exist.</returns>
    Task<IReadOnlyList<ModifierGroup>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Lists the groups with their options.</summary>
    /// <param name="status">Only groups with this status, or null for all.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The groups by name.</returns>
    Task<IReadOnlyList<ModifierGroup>> ListAsync(ItemStatus? status, CancellationToken cancellationToken);

    /// <summary>Gets the tracked assignments of a product.</summary>
    /// <param name="productId">The product.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The assignments.</returns>
    Task<IReadOnlyList<ProductModifierGroup>> GetAssignmentsAsync(Guid productId, CancellationToken cancellationToken);

    /// <summary>Reads what the options can consume about each variant; unknown or deleted variants are absent.</summary>
    /// <param name="variantIds">The variants.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The variants that exist.</returns>
    Task<IReadOnlyDictionary<Guid, ConsumableVariant>> GetConsumableVariantsAsync(IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken);

    /// <summary>Whether an active option of a non-archived group consumes a variant of the product.</summary>
    /// <param name="productId">The product.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>True when the product is consumed.</returns>
    Task<bool> IsProductConsumedAsync(Guid productId, CancellationToken cancellationToken);

    /// <summary>Moves the change instant of the products that use a group so the POS snapshot resends them.</summary>
    /// <param name="groupId">The group.</param>
    /// <param name="now">The instant.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the products are marked.</returns>
    Task TouchProductsAsync(Guid groupId, DateTimeOffset now, CancellationToken cancellationToken);
}
