// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>Catalog of the expected errors of the per-register cash settings (the codes are those of Annex C of the spec).</summary>
public static class RegisterCashSettingsErrors
{
    /// <summary>The opening difference threshold is negative.</summary>
    /// <returns>VALIDATION_FAILED on <c>opening_difference_threshold</c>.</returns>
    public static Error NegativeOpeningDifferenceThreshold() => Error.Validation("opening_difference_threshold", "must not be negative");

    /// <summary>The closing tolerance is negative.</summary>
    /// <returns>VALIDATION_FAILED on <c>closing_tolerance</c>.</returns>
    public static Error NegativeClosingTolerance() => Error.Validation("closing_tolerance", "must not be negative");

    /// <summary>The withdrawal approval threshold is negative.</summary>
    /// <returns>VALIDATION_FAILED on <c>withdrawal_approval_threshold</c>.</returns>
    public static Error NegativeWithdrawalApprovalThreshold() => Error.Validation("withdrawal_approval_threshold", "must not be negative");

    /// <summary>The register does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error RegisterNotFound() => Error.NotFound("Register not found");
}
