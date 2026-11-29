// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.SharedKernel.ValueObjects;

/// <summary>How a variant is sold (spec CAT-01 RN-6): by the piece or by weight/volume.</summary>
public enum SellBy
{
    /// <summary>Sold by the piece.</summary>
    Unit,

    /// <summary>Sold by weight or volume.</summary>
    Weight,
}

/// <summary>Kind of a tax rate (spec CFG-05 RN-2). <c>Rate</c> is in percent units for <c>Percent</c> and an amount per unit for <c>FixedPerUnit</c>.</summary>
public enum TaxRateType
{
    /// <summary>Percentage of the taxable base.</summary>
    Percent,

    /// <summary>Fixed amount per unit sold.</summary>
    FixedPerUnit,
}

/// <summary>Where the effective tax profile of a product came from (spec CFG-05 RN-3).</summary>
public enum TaxSource
{
    /// <summary>Set directly on the product.</summary>
    Product,

    /// <summary>Inherited from the product's category.</summary>
    Category,

    /// <summary>Inherited from an ancestor of the product's category.</summary>
    ParentCategory,

    /// <summary>Falls back to the business default tax profile.</summary>
    Default,
}
