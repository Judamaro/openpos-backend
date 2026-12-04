// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Contracts;

/// <summary>A modifier option as Sales sees it (CAT-05).</summary>
/// <param name="OptionId">The option.</param>
/// <param name="GroupId">The group it belongs to.</param>
/// <param name="Name">The name, copied to the sub-line.</param>
/// <param name="PriceDelta">The amount added to the price, read like the price (according to <c>prices_include_tax</c>).</param>
/// <param name="ConsumesVariantId">The variant whose stock the option consumes, or null.</param>
/// <param name="ConsumesQuantity">The quantity consumed per unit of the parent line, or null.</param>
/// <param name="IsActive">Whether the option and its group are active.</param>
public sealed record ModifierOptionInfo(Guid OptionId, Guid GroupId, string Name, decimal PriceDelta, Guid? ConsumesVariantId, decimal? ConsumesQuantity, bool IsActive);

/// <summary>An active modifier group assigned to a product, with its active options in presentation order.</summary>
/// <param name="GroupId">The group.</param>
/// <param name="Name">The name of the group.</param>
/// <param name="MinSelect">The least options to pick.</param>
/// <param name="MaxSelect">The most options to pick.</param>
/// <param name="Options">The active options.</param>
public sealed record ModifierGroupInfo(Guid GroupId, string Name, int MinSelect, int MaxSelect, IReadOnlyList<ModifierOptionInfo> Options);
