// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Modifiers;

/// <summary>An option of a modifier group as the API returns it.</summary>
/// <param name="Id">The option.</param>
/// <param name="Name">The name.</param>
/// <param name="PriceDelta">The amount added to the price.</param>
/// <param name="ConsumesVariantId">The variant whose stock the option consumes, or null.</param>
/// <param name="ConsumesQuantity">The quantity consumed per unit of the parent line, or null.</param>
/// <param name="SortOrder">The position among the options of the group.</param>
/// <param name="Status">The lifecycle status.</param>
public sealed record ModifierOptionDto(
    Guid Id,
    string Name,
    [property: MoneyString] decimal PriceDelta,
    Guid? ConsumesVariantId,
    [property: QuantityString] decimal? ConsumesQuantity,
    int SortOrder,
    ItemStatus Status);

/// <summary>A modifier group as the API returns it.</summary>
/// <param name="Id">The group.</param>
/// <param name="Name">The name.</param>
/// <param name="MinSelect">The least options to pick.</param>
/// <param name="MaxSelect">The most options to pick.</param>
/// <param name="Status">The lifecycle status.</param>
/// <param name="Options">The options by sort order.</param>
/// <param name="Version">The version (ETag).</param>
public sealed record ModifierGroupDto(Guid Id, string Name, int MinSelect, int MaxSelect, ItemStatus Status, IReadOnlyList<ModifierOptionDto> Options, int Version) : IVersioned
{
    /// <summary>Maps a group.</summary>
    /// <param name="group">The group.</param>
    /// <returns>The DTO with every option, archived ones included.</returns>
    public static ModifierGroupDto From(ModifierGroup group) => new(
        group.Id,
        group.Name,
        group.MinSelect,
        group.MaxSelect,
        group.Status,
        [.. group.Options.OrderBy(option => option.SortOrder).ThenBy(option => option.Id).Select(option => new ModifierOptionDto(option.Id, option.Name, option.PriceDelta, option.ConsumesVariantId, option.ConsumesQuantity, option.SortOrder, option.Status))],
        group.Version);
}
