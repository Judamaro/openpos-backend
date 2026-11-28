// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>Catalog of the expected errors of the stock discrepancy (the codes are those of Annex C of the spec).</summary>
public static class StockDiscrepancyErrors
{
    /// <summary>The discrepancy does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("Discrepancy not found");

    /// <summary>The discrepancy was already resolved.</summary>
    /// <returns>INVALID_STATE.</returns>
    public static Error AlreadyResolved() => Error.From(ErrorCodes.InvalidState, detail: "the discrepancy is already resolved");
}
