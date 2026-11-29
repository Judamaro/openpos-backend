// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain;

/// <summary>A system role of spec Annex A expressed as data.</summary>
/// <param name="Id">The fixed identifier of the role.</param>
/// <param name="Code">The unique code of the role.</param>
/// <param name="Name">The display name of the role.</param>
/// <param name="Permissions">The permission codes the role holds.</param>
/// <param name="Limits">The numeric limits of the role.</param>
public sealed record SystemRoleDefinition(Guid Id, string Code, string Name, IReadOnlyCollection<string> Permissions, RoleLimitValues Limits);
