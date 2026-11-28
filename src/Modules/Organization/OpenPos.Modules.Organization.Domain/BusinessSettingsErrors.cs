// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>Catalog of the expected errors of the business settings, the setup wizard and the logo (the codes are those of Annex C of the spec).</summary>
public static class BusinessSettingsErrors
{
    /// <summary>One or more settings fields are malformed.</summary>
    /// <param name="errors">The per-field errors.</param>
    /// <returns>VALIDATION_FAILED with the field errors.</returns>
    public static Error ValidationFailed(IReadOnlyList<FieldError> errors) => Error.Validation(errors);

    /// <summary>The base currency cannot change after the first sale (CFG-01 RN-2).</summary>
    /// <returns>CURRENCY_LOCKED.</returns>
    public static Error CurrencyLocked() => Error.From(ErrorCodes.CurrencyLocked, detail: "The base currency cannot change after the first sale");

    /// <summary>The setup wizard has not created the settings yet.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("The business settings do not exist yet");

    /// <summary>The setup wizard already ran.</summary>
    /// <returns>SETUP_ALREADY_COMPLETED.</returns>
    public static Error SetupAlreadyCompleted() => Error.From(ErrorCodes.SetupAlreadyCompleted);

    /// <summary>The Colombian NIT is malformed or its check digit is wrong.</summary>
    /// <returns>INVALID_TAX_ID.</returns>
    public static Error InvalidNit() => Error.From(ErrorCodes.InvalidTaxId, detail: "The NIT must have the form 900123456-7 with a valid check digit");

    /// <summary>The logo exceeds the size limit.</summary>
    /// <returns>LOGO_TOO_LARGE.</returns>
    public static Error LogoTooLarge() => Error.From(ErrorCodes.LogoTooLarge, detail: "The logo must not exceed 1 MB");

    /// <summary>The logo is not a supported or well-formed image.</summary>
    /// <param name="detail">Why the logo was rejected.</param>
    /// <returns>LOGO_INVALID_TYPE.</returns>
    public static Error LogoInvalidType(string detail) => Error.From(ErrorCodes.LogoInvalidType, detail: detail);

    /// <summary>The logo upload is not multipart/form-data.</summary>
    /// <returns>LOGO_INVALID_TYPE.</returns>
    public static Error LogoNotMultipart() => LogoInvalidType("Send the logo as multipart/form-data in the 'file' field");

    /// <summary>The logo upload has no file.</summary>
    /// <returns>VALIDATION_FAILED on <c>file</c>.</returns>
    public static Error LogoFileRequired() => Error.Validation("file", "is required");
}
