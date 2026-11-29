// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Services;

/// <summary>Any other country: a plausible document (letters, digits and dashes, 3 to 30 characters) uppercased.</summary>
internal sealed partial class GenericDocumentValidator : ICustomerDocumentValidator
{
    /// <inheritdoc />
    public int Priority => 0;

    /// <inheritdoc />
    public bool AppliesTo(string countryCode) => true;

    /// <inheritdoc />
    public Result<string> Validate(string countryCode, string documentType, string documentNumber)
    {
        var number = documentNumber.Trim().ToUpperInvariant();
        return Pattern().IsMatch(number) ? number : CustomerErrors.InvalidDocument("The document must have 3 to 30 letters, digits or dashes");
    }

    [GeneratedRegex("^[A-Z0-9][A-Z0-9-]{2,29}$")]
    private static partial Regex Pattern();
}
