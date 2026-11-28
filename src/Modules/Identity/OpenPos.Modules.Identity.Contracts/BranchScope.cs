// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Contracts;

/// <summary>The branches in which a user holds a permission through the branch of the role assignments (REP-01 RN-5).</summary>
/// <param name="AllBranches">True when at least one assignment granting the permission is not restricted to a branch.</param>
/// <param name="BranchIds">The branches of the restricted assignments (empty when <paramref name="AllBranches"/> or when the user does not hold the permission).</param>
public sealed record BranchScope(bool AllBranches, IReadOnlyList<Guid> BranchIds)
{
    /// <summary>Gets a scope that covers every branch.</summary>
    public static BranchScope Everything { get; } = new(true, []);

    /// <summary>Gets a value indicating whether the user holds the permission in some branch.</summary>
    public bool HasAny => AllBranches || BranchIds.Count > 0;

    /// <summary>Tells whether the scope covers a branch.</summary>
    /// <param name="branchId">The branch.</param>
    /// <returns>True when the user holds the permission in that branch.</returns>
    public bool Covers(Guid branchId) => AllBranches || BranchIds.Contains(branchId);
}
