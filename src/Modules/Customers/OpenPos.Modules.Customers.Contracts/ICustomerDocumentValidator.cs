// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Contracts;

/// <summary>
/// Extension point for fiscal plugins (D-03): validates and normalizes the identity document of a customer for a country (CLI-01,
/// INVALID_DOCUMENT). The core ships the rules of Colombia (CC, NIT, CE, PAS) and a permissive validator for every other country;
/// a plugin registers its own with a higher <see cref="Priority"/>.
/// </summary>
public interface ICustomerDocumentValidator
{
    /// <summary>Gets the priority; the highest wins among the validators that apply to the country.</summary>
    int Priority { get; }

    /// <summary>Whether this validator handles the country.</summary>
    /// <param name="countryCode">The ISO 3166-1 alpha-2 country code.</param>
    /// <returns><c>true</c> when the validator applies.</returns>
    bool AppliesTo(string countryCode);

    /// <summary>Returns the normalized document number (the value that is stored and compared) or INVALID_DOCUMENT.</summary>
    /// <param name="countryCode">The ISO 3166-1 alpha-2 country code.</param>
    /// <param name="documentType">The document type, upper case.</param>
    /// <param name="documentNumber">The document number as typed.</param>
    /// <returns>The normalized number, or INVALID_DOCUMENT.</returns>
    Result<string> Validate(string countryCode, string documentType, string documentNumber);
}
