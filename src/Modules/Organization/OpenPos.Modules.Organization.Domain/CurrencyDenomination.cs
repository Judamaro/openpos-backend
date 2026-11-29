// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>A bill or coin of a currency used by the cash count.</summary>
public sealed class CurrencyDenomination
{
    /// <summary>Gets or sets the identifier of the denomination.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the code of the currency the denomination belongs to.</summary>
    public string CurrencyCode { get; set; } = string.Empty;

    /// <summary>Gets or sets the face value.</summary>
    public decimal Value { get; set; }

    /// <summary>Gets or sets whether it is a bill or a coin.</summary>
    public DenominationType Kind { get; set; }
}
