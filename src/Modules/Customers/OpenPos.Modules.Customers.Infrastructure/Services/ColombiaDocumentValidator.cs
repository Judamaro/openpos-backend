// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Services;

/// <summary>
/// The document rules of Colombia (CLI-01): CC (6 to 10 digits), NIT (the check digit is verified by the business tax id validator),
/// CE (5 to 10 digits) and PAS (5 to 20 letters or digits). Fiscal plugins replace it with a higher priority.
/// </summary>
/// <param name="taxIdValidators">The tax id validators; the one with the highest priority that applies to Colombia verifies the NIT.</param>
internal sealed partial class ColombiaDocumentValidator(IEnumerable<ITaxIdValidator> taxIdValidators) : ICustomerDocumentValidator
{
    /// <inheritdoc />
    public int Priority => 100;

    /// <inheritdoc />
    public bool AppliesTo(string countryCode) => string.Equals(countryCode, "CO", StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public Result<string> Validate(string countryCode, string documentType, string documentNumber)
    {
        switch (documentType)
        {
            case "CC":
                var cc = Strip(documentNumber);
                return DigitsOnly().IsMatch(cc) && cc.Length is >= 6 and <= 10 ? cc : Invalid("A cédula (CC) has 6 to 10 digits");
            case "NIT":
                var nit = taxIdValidators
                    .Where(validator => validator.AppliesTo("CO"))
                    .OrderByDescending(validator => validator.Priority)
                    .FirstOrDefault()?
                    .Validate("CO", documentNumber.Trim());
                return nit is null || nit.IsSuccess ? nit?.Value ?? documentNumber.Trim() : Invalid(nit.Error.Detail ?? "The NIT is not valid");
            case "CE":
                var ce = Strip(documentNumber);
                return DigitsOnly().IsMatch(ce) && ce.Length is >= 5 and <= 10 ? ce : Invalid("A cédula de extranjería (CE) has 5 to 10 digits");
            case "PAS":
                var passport = Strip(documentNumber).ToUpperInvariant();
                return AlphaNumeric().IsMatch(passport) && passport.Length is >= 5 and <= 20 ? passport : Invalid("A passport (PAS) has 5 to 20 letters or digits");
            default:
                return Invalid("The document type must be CC, NIT, CE or PAS");
        }
    }

    private static string Strip(string value) => new(value.Where(character => character is not (' ' or '.' or '-')).ToArray());

    private static Error Invalid(string detail) => CustomerErrors.InvalidDocument(detail);

    [GeneratedRegex("^[0-9]+$")]
    private static partial Regex DigitsOnly();

    [GeneratedRegex("^[A-Za-z0-9]+$")]
    private static partial Regex AlphaNumeric();
}
