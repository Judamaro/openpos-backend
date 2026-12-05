// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain;

/// <summary>Group of permissions with numeric limits (spec CFG-02). System roles cannot be deleted; <c>admin</c> cannot be edited either.</summary>
public sealed partial class Role : AggregateRoot<Guid>
{
    private readonly List<RolePermission> _permissions = [];

    /// <summary>Required by Entity Framework Core.</summary>
    private Role()
    {
    }

    /// <summary>Gets the unique code of the role (lowercase letters, digits, dash or underscore).</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>Gets the display name of the role.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether the role is one of the system roles of spec Annex A.</summary>
    public bool IsSystem { get; private set; }

    /// <summary>Gets the numeric limits of the role (spec CFG-02 RN-7).</summary>
    public RoleLimitValues Limits { get; private set; } = RoleLimitValues.Unlimited;

    /// <summary>Gets the permissions granted to the role.</summary>
    public IReadOnlyCollection<RolePermission> Permissions => _permissions;

    /// <summary>Gets the codes of the permissions granted to the role.</summary>
    public IReadOnlySet<string> PermissionCodes => _permissions.Select(permission => permission.PermissionCode).ToHashSet(StringComparer.Ordinal);

    /// <summary>True for the roles nobody may edit: <c>admin</c> always holds every permission, and a plugin role holds exactly what the administrator approved at install.</summary>
    public bool IsImmutable => IsSystem && (Code == SystemRoles.AdminCode || IsPluginRole);

    /// <summary>True for the system role of a plugin service account (API-03): its code is <c>plugin:&lt;plugin id&gt;</c>.</summary>
    public bool IsPluginRole => IsSystem && Code.StartsWith(PluginCodePrefix, StringComparison.Ordinal);

    /// <summary>Prefix of the code of the system role (and of the username of the service account) of a plugin.</summary>
    public const string PluginCodePrefix = "plugin:";

    /// <summary>Creates the system role of a plugin service account (API-03). It is immutable through the roles API.</summary>
    /// <param name="pluginId">The plugin id; the code is <c>plugin:&lt;id&gt;</c>.</param>
    /// <param name="permissions">The approved permission codes.</param>
    /// <returns>The new system role.</returns>
    public static Role CreateForPlugin(string pluginId, IEnumerable<string> permissions)
    {
        var role = new Role { Id = Guid.CreateVersion7(), Code = PluginCodePrefix + pluginId, Name = "Plugin " + pluginId, IsSystem = true, Limits = RoleLimitValues.Unlimited };
        foreach (var permission in permissions.Distinct(StringComparer.Ordinal))
        {
            role._permissions.Add(RolePermission.Create(role.Id, permission));
        }

        return role;
    }

    /// <summary>Creates a custom role after validating its code, name and limits.</summary>
    /// <param name="code">The role code; trimmed and lowercased.</param>
    /// <param name="name">The display name; trimmed.</param>
    /// <param name="limits">The numeric limits of the role.</param>
    /// <param name="permissions">The permission codes to grant; duplicates are ignored.</param>
    /// <returns>The new role, or a validation error.</returns>
    public static Result<Role> Create(string code, string name, RoleLimitValues limits, IEnumerable<string> permissions)
    {
        var errors = Validate(code, name, limits);
        if (errors.Count > 0)
        {
            return Error.Validation(errors);
        }

        var role = new Role { Id = Guid.CreateVersion7(), Code = code.Trim().ToLowerInvariant(), Name = name.Trim(), Limits = limits };
        foreach (var permission in permissions.Distinct(StringComparer.Ordinal))
        {
            role._permissions.Add(RolePermission.Create(role.Id, permission));
        }

        return role;
    }

    /// <summary>Creates a system role (seeder only).</summary>
    /// <param name="definition">The system role as data.</param>
    /// <returns>The new system role.</returns>
    public static Role CreateSystem(SystemRoleDefinition definition)
    {
        var role = new Role { Id = definition.Id, Code = definition.Code, Name = definition.Name, IsSystem = true, Limits = definition.Limits };
        foreach (var permission in definition.Permissions)
        {
            role._permissions.Add(RolePermission.Create(role.Id, permission));
        }

        return role;
    }

    /// <summary>Clones this role into a new, non-system role with the same permissions and limits (spec CFG-02 RN-2).</summary>
    /// <param name="code">The code of the clone.</param>
    /// <param name="name">The name of the clone, or null to derive it from this role.</param>
    /// <returns>The cloned role, or a validation error.</returns>
    public Result<Role> Clone(string code, string? name) =>
        Create(code, string.IsNullOrWhiteSpace(name) ? $"{Name} (copy)" : name, Limits, PermissionCodes);

    /// <summary>Checks that the role may be edited.</summary>
    /// <returns>Success, or SYSTEM_ROLE_IMMUTABLE for the admin role and the plugin roles.</returns>
    public Result EnsureEditable() =>
        IsImmutable
            ? RoleErrors.AdminImmutable()
            : Result.Success();

    /// <summary>Checks that the role may be deleted.</summary>
    /// <returns>Success, or SYSTEM_ROLE_IMMUTABLE for a system role.</returns>
    public Result EnsureDeletable() =>
        IsSystem
            ? RoleErrors.SystemRoleNotDeletable()
            : Result.Success();

    /// <summary>Changes the display name.</summary>
    /// <param name="name">The new name; trimmed.</param>
    /// <returns>Success, or a validation error.</returns>
    public Result Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100)
        {
            return RoleErrors.InvalidName();
        }

        Name = name.Trim();
        return Result.Success();
    }

    /// <summary>Replaces the numeric limits.</summary>
    /// <param name="limits">The new limits.</param>
    /// <returns>Success, or a validation error.</returns>
    public Result SetLimits(RoleLimitValues limits)
    {
        var errors = Validate(Code, Name, limits);
        if (errors.Count > 0)
        {
            return Error.Validation(errors);
        }

        Limits = limits;
        return Result.Success();
    }

    /// <summary>Grants a permission to the role.</summary>
    /// <param name="permissionCode">The permission code.</param>
    /// <returns>True when it was added; false when the role already held it.</returns>
    public bool Grant(string permissionCode)
    {
        if (_permissions.Any(permission => permission.PermissionCode == permissionCode))
        {
            return false;
        }

        _permissions.Add(RolePermission.Create(Id, permissionCode));
        return true;
    }

    /// <summary>Revokes a permission from the role.</summary>
    /// <param name="permissionCode">The permission code.</param>
    /// <returns>True when it was removed; false when the role did not hold it.</returns>
    public bool Revoke(string permissionCode)
    {
        var existing = _permissions.FirstOrDefault(permission => permission.PermissionCode == permissionCode);
        return existing is not null && _permissions.Remove(existing);
    }

    /// <summary>Makes the permission set equal to <paramref name="codes"/> and returns what was added and removed.</summary>
    /// <param name="codes">The wanted permission codes.</param>
    /// <returns>The codes that were added and the codes that were removed.</returns>
    public (IReadOnlyList<string> Added, IReadOnlyList<string> Removed) ReplacePermissions(IEnumerable<string> codes)
    {
        var wanted = codes.Distinct(StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
        var removed = _permissions.Where(permission => !wanted.Contains(permission.PermissionCode)).Select(permission => permission.PermissionCode).Order().ToList();
        var added = wanted.Where(code => !_permissions.Any(permission => permission.PermissionCode == code)).Order().ToList();
        removed.ForEach(code => Revoke(code));
        added.ForEach(code => Grant(code));
        return (added, removed);
    }

    private static List<FieldError> Validate(string code, string name, RoleLimitValues limits)
    {
        var errors = new List<FieldError>();
        if (string.IsNullOrWhiteSpace(code) || !CodeRegex().IsMatch(code.Trim().ToLowerInvariant()))
        {
            errors.Add(new FieldError("code", "invalid", "must be 2 to 40 characters: lowercase letters, digits, dash or underscore"));
        }

        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100)
        {
            errors.Add(new FieldError("name", "invalid", "is required and at most 100 characters"));
        }

        if (limits.MaxDiscountPercent is < 0 or > 100)
        {
            errors.Add(new FieldError("limits.max_discount_percent", "invalid", "must be between 0 and 100"));
        }

        if (limits.MaxVoidAmount is < 0)
        {
            errors.Add(new FieldError("limits.max_void_amount", "invalid", "must not be negative"));
        }

        return errors;
    }

    [GeneratedRegex("^[a-z0-9_-]{2,40}$")]
    private static partial Regex CodeRegex();
}
