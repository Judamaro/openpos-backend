// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Ledger;

/// <summary>Checks that a branch named by a stock document exists and is active (BRANCH_INACTIVE).</summary>
/// <param name="branches">Resolves branches from the Organization module.</param>
public sealed class BranchGate(IBranchDirectory branches)
{
    /// <summary>The branch must exist and be active.</summary>
    /// <param name="branchId">The branch.</param>
    /// <param name="field">Request field that named it, for the validation error.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Success, VALIDATION_FAILED when it does not exist, or BRANCH_INACTIVE.</returns>
    public async Task<Result> RequireActiveAsync(Guid branchId, string field, CancellationToken cancellationToken)
    {
        var branch = await branches.GetAsync(branchId, cancellationToken);
        if (branch is null)
        {
            return StockTransferErrors.UnknownBranch(field);
        }

        return branch.IsActive ? Result.Success() : Error.From(ErrorCodes.BranchInactive, detail: $"The branch {branch.Code} is inactive");
    }
}
