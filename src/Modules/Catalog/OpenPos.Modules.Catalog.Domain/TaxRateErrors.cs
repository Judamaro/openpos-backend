// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>Catalog of the expected errors of tax rates (CFG-05; the codes are those of Annex C of the spec).</summary>
public static class TaxRateErrors
{
    /// <summary>The tax rate does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("Tax rate not found");

    /// <summary>The rate name is empty or longer than 100 characters.</summary>
    /// <returns>VALIDATION_FAILED on <c>name</c>.</returns>
    public static Error InvalidName() => Error.Validation("name", "must be 1 to 100 characters");

    /// <summary>The fiscal code is longer than 10 characters.</summary>
    /// <returns>VALIDATION_FAILED on <c>fiscal_code</c>.</returns>
    public static Error FiscalCodeTooLong() => Error.Validation("fiscal_code", "must be at most 10 characters");

    /// <summary>The rate value is out of range for its type or has more than six decimals.</summary>
    /// <param name="type">The type of the rate, which decides the allowed range.</param>
    /// <returns>VALIDATION_FAILED on <c>rate</c>.</returns>
    public static Error InvalidRate(TaxRateType type) => Error.Validation(
        "rate",
        type == TaxRateType.Percent ? "must be between 0 and 100 with at most 6 decimals" : "must be a non-negative amount with at most 6 decimals");

    /// <summary>The validity period ends before it starts.</summary>
    /// <returns>VALIDATION_FAILED on <c>valid_to</c>.</returns>
    public static Error PeriodInverted() => Error.Validation("valid_to", "must not be earlier than valid_from", "period_inverted");

    /// <summary>Another active rate of the same lineage covers part of the validity period.</summary>
    /// <param name="clashName">The name of the rate that overlaps.</param>
    /// <param name="validFrom">The start of the overlapping rate, already formatted.</param>
    /// <param name="validTo">The end of the overlapping rate, already formatted.</param>
    /// <returns>RATE_PERIOD_OVERLAP.</returns>
    public static Error PeriodOverlap(string clashName, string validFrom, string validTo) =>
        Error.From(ErrorCodes.RatePeriodOverlap, detail: $"'{clashName}' already has a rate valid from {validFrom} to {validTo}");

    /// <summary>The rate belongs to a tax profile and cannot be deleted.</summary>
    /// <returns>TAX_PROFILE_IN_USE.</returns>
    public static Error InUse() =>
        Error.From(ErrorCodes.TaxProfileInUse, detail: "The rate belongs to a tax profile; remove it from the profile or deactivate the rate instead");
}
