// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Contracts;

/// <summary>
/// Extension point for fiscal plugins (D-03): validates and normalizes the business tax id of a country. The core ships a NIT
/// validator for CO and a pass-through for every other country; a plugin registers its own with a higher <see cref="Priority"/>.
/// </summary>
public interface ITaxIdValidator
{
    /// <summary>Highest priority wins among the validators that apply to the country.</summary>
    int Priority { get; }

    /// <summary>Whether the validator handles the country.</summary>
    /// <param name="countryCode">ISO 3166-1 alpha-2 country code.</param>
    /// <returns>True when it applies.</returns>
    bool AppliesTo(string countryCode);

    /// <summary>Returns the normalized tax id (the value that is stored) or INVALID_TAX_ID.</summary>
    /// <param name="countryCode">ISO 3166-1 alpha-2 country code.</param>
    /// <param name="taxId">The tax id as typed.</param>
    /// <returns>The normalized tax id, or INVALID_TAX_ID.</returns>
    Result<string> Validate(string countryCode, string taxId);
}
