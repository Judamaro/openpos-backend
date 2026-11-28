// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain;

/// <summary>Assignment of a role to a user, optionally restricted to one branch (null = all branches). Spec CFG-02 RN-1.</summary>
public sealed class UserRole
{
    /// <summary>Required by Entity Framework Core.</summary>
    private UserRole()
    {
    }

    /// <summary>Gets the identifier of the assignment.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the identifier of the user.</summary>
    public Guid UserId { get; private set; }

    /// <summary>Gets the identifier of the assigned role.</summary>
    public Guid RoleId { get; private set; }

    /// <summary>Gets the branch the assignment is restricted to, or null for all branches.</summary>
    public Guid? BranchId { get; private set; }

    /// <summary>Checks whether this assignment is the given pair.</summary>
    /// <param name="roleId">The role identifier.</param>
    /// <param name="branchId">The branch identifier, or null for all branches.</param>
    /// <returns>True when both match.</returns>
    public bool Is(Guid roleId, Guid? branchId) => RoleId == roleId && BranchId == branchId;

    internal static UserRole Create(Guid userId, Guid roleId, Guid? branchId) =>
        new() { Id = Guid.CreateVersion7(), UserId = userId, RoleId = roleId, BranchId = branchId };
}
