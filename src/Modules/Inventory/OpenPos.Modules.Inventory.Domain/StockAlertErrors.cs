// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>Catalog of the expected errors of the low-stock alert (the codes are those of Annex C of the spec).</summary>
public static class StockAlertErrors
{
    /// <summary>The alert does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("Alert not found");

    /// <summary>The alert is not ACTIVE, so it cannot be dismissed.</summary>
    /// <param name="status">The current status.</param>
    /// <returns>INVALID_STATE.</returns>
    public static Error NotActive(AlertStatus status) =>
        Error.From(ErrorCodes.InvalidState, detail: $"the alert is {status.ToString().ToUpperInvariant()}, not ACTIVE");

    /// <summary>An ACTIVE alert already exists for the variant in the branch (the unique index rejected a second one).</summary>
    /// <returns>INVALID_STATE.</returns>
    public static Error ActiveAlertExists() => Error.From(ErrorCodes.InvalidState, detail: "An active alert already exists");
}
