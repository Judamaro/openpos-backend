// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Application.Services;

/// <summary>Checks that the supplier and the branch a purchasing document names exist and are active (SUPPLIER_INACTIVE, BRANCH_INACTIVE).</summary>
/// <param name="suppliers">Supplier repository.</param>
/// <param name="branches">Resolves branches from the Organization module.</param>
internal sealed class PurchasingGate(ISupplierRepository suppliers, IBranchDirectory branches)
{
    /// <summary>The supplier must exist and be active; its row stays locked <c>FOR SHARE</c> until the transaction ends.</summary>
    /// <param name="supplierId">The supplier.</param>
    /// <param name="field">Request field that named it, for the validation error.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Success, VALIDATION_FAILED when it does not exist, or SUPPLIER_INACTIVE.</returns>
    public async Task<Result> RequireActiveSupplierAsync(Guid supplierId, string field, CancellationToken cancellationToken)
    {
        var supplier = supplierId == Guid.Empty ? null : await suppliers.GetSharedAsync(supplierId, cancellationToken);
        if (supplier is null)
        {
            return PurchaseOrderErrors.UnknownSupplier(field);
        }

        return supplier.IsActive ? Result.Success() : SupplierErrors.Inactive();
    }

    /// <summary>The branch must exist and be active.</summary>
    /// <param name="branchId">The branch.</param>
    /// <param name="field">Request field that named it, for the validation error.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Success, VALIDATION_FAILED when it does not exist, or BRANCH_INACTIVE.</returns>
    public async Task<Result> RequireActiveBranchAsync(Guid branchId, string field, CancellationToken cancellationToken)
    {
        var branch = branchId == Guid.Empty ? null : await branches.GetAsync(branchId, cancellationToken);
        if (branch is null)
        {
            return PurchaseOrderErrors.UnknownBranch(field);
        }

        return branch.IsActive ? Result.Success() : Error.From(ErrorCodes.BranchInactive, detail: $"The branch {branch.Code} is inactive");
    }
}
