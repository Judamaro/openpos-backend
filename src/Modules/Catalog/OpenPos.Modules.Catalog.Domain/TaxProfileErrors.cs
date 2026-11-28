// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>Catalog of the expected errors of tax profiles and tax templates (CFG-05; the codes are those of Annex C of the spec).</summary>
public static class TaxProfileErrors
{
    /// <summary>The tax profile does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("Tax profile not found");

    /// <summary>The profile name is empty or longer than 100 characters.</summary>
    /// <returns>VALIDATION_FAILED on <c>name</c>.</returns>
    public static Error InvalidName() => Error.Validation("name", "must be 1 to 100 characters");

    /// <summary>A rate is listed twice in the same profile.</summary>
    /// <returns>VALIDATION_FAILED on <c>rate_ids</c>.</returns>
    public static Error DuplicateRate() => Error.Validation("rate_ids", "a rate can appear only once in a profile", "duplicate_rate");

    /// <summary>One or more of the listed rates do not exist.</summary>
    /// <returns>VALIDATION_FAILED on <c>rate_ids</c>.</returns>
    public static Error UnknownRate() => Error.Validation("rate_ids", "one or more rates do not exist", "unknown_rate");

    /// <summary>The referenced tax profile does not exist or is inactive.</summary>
    /// <returns>VALIDATION_FAILED on <c>tax_profile_id</c>.</returns>
    public static Error UnknownProfile() => Error.Validation("tax_profile_id", "the tax profile does not exist or is inactive", "unknown_tax_profile");

    /// <summary>The default profile cannot simply be unset.</summary>
    /// <returns>DEFAULT_PROFILE_REQUIRED.</returns>
    public static Error DefaultRequired() => Error.From(ErrorCodes.DefaultProfileRequired, detail: "Designate another default profile first");

    /// <summary>The default profile cannot be deactivated.</summary>
    /// <returns>DEFAULT_PROFILE_REQUIRED.</returns>
    public static Error DefaultCannotBeDeactivated() =>
        Error.From(ErrorCodes.DefaultProfileRequired, detail: "The default profile cannot be deactivated; designate another default first");

    /// <summary>The default profile cannot be deleted.</summary>
    /// <returns>DEFAULT_PROFILE_REQUIRED.</returns>
    public static Error DefaultCannotBeDeleted() =>
        Error.From(ErrorCodes.DefaultProfileRequired, detail: "The default profile cannot be deleted; designate another default first");

    /// <summary>Another profile became the default at the same time; raised by the unique index when two requests race.</summary>
    /// <returns>DEFAULT_PROFILE_REQUIRED.</returns>
    public static Error DefaultTakenConcurrently() =>
        Error.From(ErrorCodes.DefaultProfileRequired, detail: "Another profile became the default at the same time");

    /// <summary>The profile is assigned to categories or products and cannot be deleted.</summary>
    /// <returns>TAX_PROFILE_IN_USE.</returns>
    public static Error InUse() =>
        Error.From(ErrorCodes.TaxProfileInUse, detail: "The profile is assigned to categories or products; deactivate it instead of deleting it");

    /// <summary>The requested tax template is not registered.</summary>
    /// <param name="template">The template code as received.</param>
    /// <param name="available">The codes of the registered templates.</param>
    /// <returns>VALIDATION_FAILED on <c>template</c>.</returns>
    public static Error UnknownTemplate(string template, IEnumerable<string> available) =>
        Error.Validation("template", $"unknown template '{template}'; available: {string.Join(", ", available)}", "unknown_template");
}
