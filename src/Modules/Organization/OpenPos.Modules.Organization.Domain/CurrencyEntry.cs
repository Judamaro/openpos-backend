// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>ISO 4217 currency (reference data).</summary>
public sealed class CurrencyEntry : AuditedRow
{
    /// <summary>Gets or sets the ISO 4217 alphabetic code.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>Gets or sets the English name of the currency.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the number of decimals of the minor unit.</summary>
    public int MinorUnits { get; set; }

    /// <summary>Gets or sets the currency symbol.</summary>
    public string Symbol { get; set; } = string.Empty;
}
