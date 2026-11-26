// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Modules.Organization.Contracts;
using OpenPos.Modules.Organization.Domain;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Organization.Application.Services;

/// <summary>Colombian NIT with DIAN check digit. Stores the canonical <c>900123456-8</c> form.</summary>
public sealed class ColombiaTaxIdValidator : ITaxIdValidator
{
    public int Priority => 100;

    public bool AppliesTo(string countryCode) => string.Equals(countryCode, "CO", StringComparison.OrdinalIgnoreCase);

    public Result<string> Validate(string countryCode, string taxId) =>
        ColombianNit.TryNormalize(taxId) is { } normalized
            ? normalized
            : Error.From(ErrorCodes.InvalidTaxId, detail: "The NIT must have the form 900123456-7 with a valid check digit");
}

/// <summary>Accepts any tax id of the countries without a specific validator (the fiscal plugin is responsible for stricter rules).</summary>
public sealed class PassThroughTaxIdValidator : ITaxIdValidator
{
    public int Priority => 0;

    public bool AppliesTo(string countryCode) => true;

    public Result<string> Validate(string countryCode, string taxId) => taxId.Trim();
}

public static class TaxIdValidation
{
    /// <summary>Runs the applicable validator with the highest priority.</summary>
    public static Result<string> Validate(IEnumerable<ITaxIdValidator> validators, string countryCode, string taxId)
    {
        var validator = validators.Where(v => v.AppliesTo(countryCode)).OrderByDescending(v => v.Priority).FirstOrDefault();
        return validator is null ? taxId.Trim() : validator.Validate(countryCode, taxId);
    }
}
