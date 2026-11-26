// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.SharedKernel.ValueObjects;

/// <summary>How a variant is sold (spec CAT-01 RN-6): by the piece or by weight/volume.</summary>
public enum SellBy
{
    Unit,
    Weight,
}

/// <summary>Kind of a tax rate (spec CFG-05 RN-2). <c>Rate</c> is in percent units for <c>Percent</c> and an amount per unit for <c>FixedPerUnit</c>.</summary>
public enum TaxRateType
{
    Percent,
    FixedPerUnit,
}

/// <summary>Where the effective tax profile of a product came from (spec CFG-05 RN-3).</summary>
public enum TaxSource
{
    Product,
    Category,
    ParentCategory,
    Default,
}
