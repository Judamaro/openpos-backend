// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain;

/// <summary>Row of the permission catalog seeded from <see cref="PermissionCodes"/>.</summary>
/// <param name="Code">The permission code.</param>
/// <param name="Module">The module the permission belongs to.</param>
/// <param name="Description">What the permission allows.</param>
/// <param name="IsSensitive">Whether the permission is sensitive.</param>
public sealed record PermissionDefinition(string Code, string Module, string Description, bool IsSensitive);
