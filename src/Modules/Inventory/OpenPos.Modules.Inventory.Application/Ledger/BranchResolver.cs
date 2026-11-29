// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Ledger;

/// <summary>Resolves the branch an inventory request refers to.</summary>
internal static class BranchResolver
{
    /// <summary>The requested branch, else the branch of the caller's token; a validation error when neither exists.</summary>
    /// <param name="requested">The branch named in the request, if any.</param>
    /// <param name="actor">The current caller.</param>
    /// <returns>The branch id, or VALIDATION_FAILED on <c>branch_id</c>.</returns>
    public static Result<Guid> Resolve(Guid? requested, ICurrentActor actor)
    {
        var branch = requested ?? actor.BranchId;
        if (branch is { } id && id != Guid.Empty)
        {
            return id;
        }

        return StockLevelErrors.BranchRequired();
    }
}
