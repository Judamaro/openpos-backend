// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>One value of a <see cref="ProductOption"/> (for example "M" of Talla).</summary>
public sealed class ProductOptionValue : VersionedEntity<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private ProductOptionValue()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ProductOptionValue" /> class.</summary>
    /// <param name="optionId">The option the value belongs to.</param>
    /// <param name="value">The text of the value.</param>
    /// <param name="sortOrder">The position among the values of the option.</param>
    internal ProductOptionValue(Guid optionId, string value, int sortOrder)
    {
        Id = Guid.CreateVersion7();
        OptionId = optionId;
        Value = value;
        SortOrder = sortOrder;
    }

    /// <summary>Gets the option the value belongs to.</summary>
    public Guid OptionId { get; private set; }

    /// <summary>Gets the text of the value, 1 to 30 characters.</summary>
    public string Value { get; internal set; } = string.Empty;

    /// <summary>Gets the position among the values of the option.</summary>
    public int SortOrder { get; internal set; }
}
