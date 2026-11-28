// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain;

/// <summary>A role assignment as requested by a client: the pair that identifies it.</summary>
/// <param name="RoleId">The role identifier.</param>
/// <param name="BranchId">The branch the assignment is restricted to, or null for all branches.</param>
public readonly record struct RoleAssignment(Guid RoleId, Guid? BranchId);
