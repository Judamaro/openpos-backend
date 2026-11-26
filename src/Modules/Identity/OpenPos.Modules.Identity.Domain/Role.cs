// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text.RegularExpressions;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Identity.Domain;

public sealed class RolePermission
{
    private RolePermission()
    {
    }

    public Guid RoleId { get; private set; }

    public string PermissionCode { get; private set; } = string.Empty;

    internal static RolePermission Create(Guid roleId, string code) => new() { RoleId = roleId, PermissionCode = code };
}

/// <summary>Group of permissions with numeric limits (spec CFG-02). System roles cannot be deleted; <c>admin</c> cannot be edited either.</summary>
public sealed partial class Role : AggregateRoot<Guid>
{
    private readonly List<RolePermission> _permissions = [];

    private Role()
    {
    }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public bool IsSystem { get; private set; }

    public RoleLimitValues Limits { get; private set; } = RoleLimitValues.Unlimited;

    public IReadOnlyCollection<RolePermission> Permissions => _permissions;

    public IReadOnlySet<string> PermissionCodes => _permissions.Select(p => p.PermissionCode).ToHashSet(StringComparer.Ordinal);

    /// <summary>True for the role nobody may edit: <c>admin</c> always holds every permission.</summary>
    public bool IsImmutable => IsSystem && Code == SystemRoles.AdminCode;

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
    public Result<Role> Clone(string code, string? name) =>
        Create(code, string.IsNullOrWhiteSpace(name) ? $"{Name} (copy)" : name, Limits, PermissionCodes);

    public Result EnsureEditable() =>
        IsImmutable
            ? Error.From(ErrorCodes.SystemRoleImmutable, detail: "The admin role cannot be modified")
            : Result.Success();

    public Result EnsureDeletable() =>
        IsSystem
            ? Error.From(ErrorCodes.SystemRoleImmutable, detail: "System roles cannot be deleted")
            : Result.Success();

    public Result Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100)
        {
            return Error.Validation("name", "is required and at most 100 characters");
        }

        Name = name.Trim();
        return Result.Success();
    }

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

    public bool Grant(string permissionCode)
    {
        if (_permissions.Any(p => p.PermissionCode == permissionCode))
        {
            return false;
        }

        _permissions.Add(RolePermission.Create(Id, permissionCode));
        return true;
    }

    public bool Revoke(string permissionCode)
    {
        var existing = _permissions.FirstOrDefault(p => p.PermissionCode == permissionCode);
        return existing is not null && _permissions.Remove(existing);
    }

    /// <summary>Makes the permission set equal to <paramref name="codes"/> and returns what was added and removed.</summary>
    public (IReadOnlyList<string> Added, IReadOnlyList<string> Removed) ReplacePermissions(IEnumerable<string> codes)
    {
        var wanted = codes.Distinct(StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
        var removed = _permissions.Where(p => !wanted.Contains(p.PermissionCode)).Select(p => p.PermissionCode).Order().ToList();
        var added = wanted.Where(c => !_permissions.Any(p => p.PermissionCode == c)).Order().ToList();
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
