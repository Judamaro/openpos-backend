// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Organization.Contracts;

/// <summary>
/// Extension point for fiscal plugins (D-03): validates and normalizes the business tax id of a country. The core ships a NIT
/// validator for CO and a pass-through for every other country; a plugin registers its own with a higher <see cref="Priority"/>.
/// </summary>
public interface ITaxIdValidator
{
    /// <summary>Highest priority wins among the validators that apply to the country.</summary>
    int Priority { get; }

    bool AppliesTo(string countryCode);

    /// <summary>Returns the normalized tax id (the value that is stored) or INVALID_TAX_ID.</summary>
    Result<string> Validate(string countryCode, string taxId);
}
