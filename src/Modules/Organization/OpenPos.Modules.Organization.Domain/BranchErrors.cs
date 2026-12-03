// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>Catalog of the expected errors of branches (the codes are those of Annex C of the spec).</summary>
public static class BranchErrors
{
    /// <summary>The branch does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("Branch not found");

    /// <summary>Another branch (active or not) has the code.</summary>
    /// <returns>BRANCH_CODE_TAKEN.</returns>
    public static Error CodeTaken() => Error.From(ErrorCodes.BranchCodeTaken, detail: "The branch code is already used by another branch");

    /// <summary>The main branch cannot be deactivated.</summary>
    /// <returns>BRANCH_IS_MAIN.</returns>
    public static Error IsMain() => Error.From(ErrorCodes.BranchIsMain, detail: "Make another branch the main one before deactivating this branch");

    /// <summary>The branch still has active registers.</summary>
    /// <returns>BRANCH_HAS_ACTIVE_REGISTERS.</returns>
    public static Error HasActiveRegisters() => Error.From(ErrorCodes.BranchHasActiveRegisters, detail: "Deactivate the registers of the branch first");

    /// <summary>The branch is inactive, so it cannot receive registers or become the main branch.</summary>
    /// <returns>BRANCH_INACTIVE.</returns>
    public static Error Inactive() => Error.From(ErrorCodes.BranchInactive, detail: "The branch is inactive");

    /// <summary>Another change made the branch main concurrently.</summary>
    /// <returns>INVALID_STATE.</returns>
    public static Error MainConflict() => Error.From(ErrorCodes.InvalidState, detail: "The main branch changed concurrently; retry");
}
