// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Contracts;

/// <summary>A payment method as Sales needs it. <see cref="BranchIds"/> null means every branch.</summary>
/// <param name="Id">The payment method id.</param>
/// <param name="Code">The stable lowercase code.</param>
/// <param name="Name">The display name.</param>
/// <param name="Kind">The kind.</param>
/// <param name="RequiresReference">Whether a payment needs a reference.</param>
/// <param name="OpensDrawer">Whether the drawer opens for the method.</param>
/// <param name="IsActive">Whether the method is offered.</param>
/// <param name="BranchIds">The branches where the method is offered; <c>null</c> means every branch.</param>
/// <param name="PluginProvider">The plugin that processes the payments of the method; Sales rejects such methods in the MVP.</param>
public sealed record PaymentMethodInfo(
    Guid Id,
    string Code,
    string Name,
    PaymentMethodKind Kind,
    bool RequiresReference,
    bool OpensDrawer,
    bool IsActive,
    IReadOnlyList<Guid>? BranchIds,
    string? PluginProvider = null)
{
    /// <summary>Whether the method is active and offered in the branch.</summary>
    /// <param name="branchId">The branch.</param>
    /// <returns><c>true</c> when the method can be used in the branch.</returns>
    public bool IsAvailableIn(Guid branchId) => IsActive && (BranchIds is null || BranchIds.Contains(branchId));
}
