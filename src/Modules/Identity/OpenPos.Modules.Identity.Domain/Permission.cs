// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain;

/// <summary>A permission of the catalog (spec Annex A): <c>module.resource.action</c>.</summary>
public sealed class Permission : AuditedRow
{
    /// <summary>Gets or sets the permission code, for example <c>sales.void</c>.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>Gets or sets the module the permission belongs to.</summary>
    public string Module { get; set; } = string.Empty;

    /// <summary>Gets or sets the human-readable description of what the permission allows.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the permission is sensitive and requires a supervisor override for roles without it.</summary>
    public bool IsSensitive { get; set; }
}
