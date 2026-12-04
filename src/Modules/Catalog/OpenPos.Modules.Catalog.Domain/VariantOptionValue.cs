// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>The value a variant takes on one option axis.</summary>
public sealed class VariantOptionValue : AuditedRow
{
    /// <summary>Required by Entity Framework Core.</summary>
    private VariantOptionValue()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="VariantOptionValue" /> class.</summary>
    /// <param name="variantId">The variant.</param>
    /// <param name="optionId">The option axis.</param>
    /// <param name="valueId">The value of the axis.</param>
    internal VariantOptionValue(Guid variantId, Guid optionId, Guid valueId)
    {
        VariantId = variantId;
        OptionId = optionId;
        ValueId = valueId;
    }

    /// <summary>Gets the variant.</summary>
    public Guid VariantId { get; private set; }

    /// <summary>Gets the option axis.</summary>
    public Guid OptionId { get; private set; }

    /// <summary>Gets the value of the axis.</summary>
    public Guid ValueId { get; internal set; }
}
