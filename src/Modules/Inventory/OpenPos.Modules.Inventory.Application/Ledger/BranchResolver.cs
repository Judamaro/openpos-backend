// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Security;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Inventory.Application.Ledger;

internal static class BranchResolver
{
    /// <summary>The requested branch, else the branch of the caller's token; a validation error when neither exists.</summary>
    public static Result<Guid> Resolve(Guid? requested, ICurrentActor actor)
    {
        var branch = requested ?? actor.BranchId;
        if (branch is { } id && id != Guid.Empty)
        {
            return id;
        }

        return Error.Validation("branch_id", "branch_id is required (the token carries no branch)", "required");
    }
}
