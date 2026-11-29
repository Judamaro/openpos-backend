// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Services;

/// <summary>Picks and runs the tax id validator that applies to a country.</summary>
internal static class TaxIdValidation
{
    /// <summary>Runs the applicable validator with the highest priority.</summary>
    /// <param name="validators">The registered validators.</param>
    /// <param name="countryCode">ISO 3166-1 alpha-2 country code.</param>
    /// <param name="taxId">The tax id as typed.</param>
    /// <returns>The normalized tax id, or the validator's failure; the trimmed id when no validator applies.</returns>
    public static Result<string> Validate(IEnumerable<ITaxIdValidator> validators, string countryCode, string taxId)
    {
        var validator = validators.Where(candidate => candidate.AppliesTo(countryCode)).OrderByDescending(candidate => candidate.Priority).FirstOrDefault();
        return validator is null ? taxId.Trim() : validator.Validate(countryCode, taxId);
    }
}
