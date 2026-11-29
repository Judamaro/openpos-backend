// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Abstractions;

/// <summary>Effective permissions of a user in a branch (union of the roles assigned there or on all branches).</summary>
/// <param name="Permissions">The permission codes the user holds.</param>
/// <param name="Limits">The most permissive limits among the roles.</param>
public sealed record EffectivePermissions(IReadOnlySet<string> Permissions, RoleLimits Limits);
