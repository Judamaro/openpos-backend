// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Services;

/// <summary>Colombian NIT with DIAN check digit. Stores the canonical <c>900123456-8</c> form.</summary>
public sealed class ColombiaTaxIdValidator : ITaxIdValidator
{
    /// <inheritdoc />
    public int Priority => 100;

    /// <inheritdoc />
    public bool AppliesTo(string countryCode) => string.Equals(countryCode, "CO", StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public Result<string> Validate(string countryCode, string taxId) =>
        ColombianNit.TryNormalize(taxId) is { } normalized
            ? normalized
            : BusinessSettingsErrors.InvalidNit();
}
