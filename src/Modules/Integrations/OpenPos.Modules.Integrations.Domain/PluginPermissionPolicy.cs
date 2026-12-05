// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Domain;

/// <summary>The permissions a plugin must never hold because they would let it escalate: it could grant itself anything (ADR 0016, decision 9).</summary>
public static class PluginPermissionPolicy
{
    private static readonly HashSet<string> Forbidden = new(StringComparer.Ordinal)
    {
        PermissionCodes.PluginsManage,
        PermissionCodes.RolesManage,
        PermissionCodes.UsersCreate,
        PermissionCodes.UsersUpdate,
        PermissionCodes.SystemKeysManage,
    };

    /// <summary>Whether a permission would let a plugin escalate (<c>plugins.manage</c>, <c>integrations.*</c>, <c>roles.manage</c>, <c>users.create</c>, <c>users.update</c>, <c>system.keys.manage</c>).</summary>
    /// <param name="permission">The permission code.</param>
    /// <returns>True when a plugin cannot be granted it.</returns>
    public static bool IsEscalating(string permission) =>
        Forbidden.Contains(permission) || permission.StartsWith("integrations.", StringComparison.Ordinal);

    /// <summary>Finds the requested permissions a plugin cannot get: the ones that escalate and the ones that are not in the catalog.</summary>
    /// <param name="requested">The permissions the manifest asks for.</param>
    /// <returns>The offending codes, ordered; empty when all are acceptable.</returns>
    public static IReadOnlyList<string> Denied(IEnumerable<string> requested) =>
        [.. requested.Where(permission => IsEscalating(permission) || !PermissionCodes.All.Contains(permission)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>Compares the approved permissions with the requested ones: an install approves exactly what the manifest asks for.</summary>
    /// <param name="requested">The permissions of the manifest.</param>
    /// <param name="approved">The permissions the administrator approved.</param>
    /// <returns>The field errors (what is missing and what is extra); empty when both sets are equal.</returns>
    public static IReadOnlyList<FieldError> Difference(IEnumerable<string> requested, IEnumerable<string>? approved)
    {
        var wanted = requested.ToHashSet(StringComparer.Ordinal);
        var given = (approved ?? []).ToHashSet(StringComparer.Ordinal);
        var errors = new List<FieldError>();
        foreach (var missing in wanted.Except(given).Order(StringComparer.Ordinal))
        {
            errors.Add(new FieldError("approved_permissions", "missing_permission", $"'{missing}' is requested by the plugin and was not approved"));
        }

        foreach (var extra in given.Except(wanted).Order(StringComparer.Ordinal))
        {
            errors.Add(new FieldError("approved_permissions", "unrequested_permission", $"'{extra}' was approved but the plugin does not request it"));
        }

        return errors;
    }
}
