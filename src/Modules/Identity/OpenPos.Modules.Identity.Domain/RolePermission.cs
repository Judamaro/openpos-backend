// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain;

/// <summary>A permission granted to a role.</summary>
public sealed class RolePermission : AuditedRow
{
    /// <summary>Required by Entity Framework Core.</summary>
    private RolePermission()
    {
    }

    /// <summary>Gets the identifier of the role that holds the permission.</summary>
    public Guid RoleId { get; private set; }

    /// <summary>Gets the code of the granted permission.</summary>
    public string PermissionCode { get; private set; } = string.Empty;

    internal static RolePermission Create(Guid roleId, string code) => new() { RoleId = roleId, PermissionCode = code };
}
