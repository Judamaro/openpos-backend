// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>Catalog of the expected errors of the currency reference data (the codes are those of Annex C of the spec).</summary>
public static class CurrencyErrors
{
    /// <summary>The code is not an ISO 4217 currency of the catalog.</summary>
    /// <param name="field">The offending field.</param>
    /// <returns>VALIDATION_FAILED on <paramref name="field"/>.</returns>
    public static Error NotIso4217(string field) => Error.Validation(field, "is not an ISO 4217 currency", "unknown_currency");

    /// <summary>The currency does not exist.</summary>
    /// <param name="code">The requested code.</param>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound(string code) => Error.NotFound($"Unknown currency {code}");
}
