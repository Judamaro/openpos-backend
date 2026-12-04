// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>An option of a <see cref="ModifierGroup"/> ("Extra queso"): adds a price and may consume stock of an ingredient variant.</summary>
public sealed class ModifierOption : VersionedEntity<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private ModifierOption()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ModifierOption" /> class.</summary>
    /// <param name="groupId">The group the option belongs to.</param>
    /// <param name="input">The validated data of the option.</param>
    /// <param name="sortOrder">The position among the options of the group.</param>
    internal ModifierOption(Guid groupId, ModifierOptionInput input, int sortOrder)
    {
        Id = input.Id ?? Guid.CreateVersion7();
        GroupId = groupId;
        Name = input.Name.Trim();
        PriceDelta = input.PriceDelta;
        ConsumesVariantId = input.ConsumesVariantId;
        ConsumesQuantity = input.ConsumesQuantity;
        SortOrder = sortOrder;
    }

    /// <summary>Gets the group the option belongs to.</summary>
    public Guid GroupId { get; private set; }

    /// <summary>Gets the name, 1 to 60 characters.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the amount added to the price of the line, zero or more (read like the price, according to <c>prices_include_tax</c>).</summary>
    public decimal PriceDelta { get; private set; }

    /// <summary>Gets the variant whose stock the option consumes, or null.</summary>
    public Guid? ConsumesVariantId { get; private set; }

    /// <summary>Gets the quantity of <see cref="ConsumesVariantId"/> consumed per unit of the parent line, or null.</summary>
    public decimal? ConsumesQuantity { get; private set; }

    /// <summary>Gets the position among the options of the group.</summary>
    public int SortOrder { get; private set; }

    /// <summary>Gets the lifecycle status.</summary>
    public ItemStatus Status { get; private set; } = ItemStatus.Active;

    internal bool Apply(ModifierOptionInput input, int sortOrder)
    {
        var changed = false;
        changed |= Set(Name, input.Name.Trim(), value => Name = value);
        changed |= Set(PriceDelta, input.PriceDelta, value => PriceDelta = value);
        changed |= Set(ConsumesVariantId, input.ConsumesVariantId, value => ConsumesVariantId = value);
        changed |= Set(ConsumesQuantity, input.ConsumesQuantity, value => ConsumesQuantity = value);
        changed |= Set(SortOrder, sortOrder, value => SortOrder = value);
        changed |= Set(Status, ItemStatus.Active, value => Status = value);
        return changed;
    }

    internal bool Archive() => Set(Status, ItemStatus.Archived, value => Status = value);

    private static bool Set<T>(T current, T next, Action<T> assign)
    {
        if (EqualityComparer<T>.Default.Equals(current, next))
        {
            return false;
        }

        assign(next);
        return true;
    }
}
