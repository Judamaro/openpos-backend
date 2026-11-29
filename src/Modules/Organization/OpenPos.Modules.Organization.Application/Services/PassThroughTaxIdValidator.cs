// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Services;

/// <summary>Accepts any tax id of the countries without a specific validator (the fiscal plugin is responsible for stricter rules).</summary>
public sealed class PassThroughTaxIdValidator : ITaxIdValidator
{
    /// <inheritdoc />
    public int Priority => 0;

    /// <inheritdoc />
    public bool AppliesTo(string countryCode) => true;

    /// <inheritdoc />
    public Result<string> Validate(string countryCode, string taxId) => taxId.Trim();
}
