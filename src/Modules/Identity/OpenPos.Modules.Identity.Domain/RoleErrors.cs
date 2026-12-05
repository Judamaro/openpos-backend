// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain;

/// <summary>Catalog of the expected errors of the role aggregate and of the permission catalog (the codes are those of Annex C of the spec).</summary>
public static class RoleErrors
{
    /// <summary>The role does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("Role not found");

    /// <summary>The role code is already used by another role.</summary>
    /// <returns>VALIDATION_FAILED on <c>code</c>.</returns>
    public static Error CodeTaken() => Error.Validation("code", "is already in use", "role_code_taken");

    /// <summary>The role to clone does not exist.</summary>
    /// <returns>VALIDATION_FAILED on <c>clone_from</c>.</returns>
    public static Error UnknownCloneSource() => Error.Validation("clone_from", "unknown role", "unknown_role");

    /// <summary>The name is empty or too long.</summary>
    /// <returns>VALIDATION_FAILED on <c>name</c>.</returns>
    public static Error InvalidName() => Error.Validation("name", "is required and at most 100 characters");

    /// <summary>The administrator role and the roles of plugins cannot be modified.</summary>
    /// <returns>SYSTEM_ROLE_IMMUTABLE.</returns>
    public static Error AdminImmutable() => Error.From(ErrorCodes.SystemRoleImmutable, detail: "The admin role and the plugin roles cannot be modified");

    /// <summary>System roles cannot be deleted.</summary>
    /// <returns>SYSTEM_ROLE_IMMUTABLE.</returns>
    public static Error SystemRoleNotDeletable() => Error.From(ErrorCodes.SystemRoleImmutable, detail: "System roles cannot be deleted");

    /// <summary>Some permission codes are not in the catalog.</summary>
    /// <param name="field">The field that holds the codes, for example <c>permissions</c> or <c>scopes</c>.</param>
    /// <param name="unknown">The codes that are not in the catalog.</param>
    /// <returns>VALIDATION_FAILED on <paramref name="field" />.</returns>
    public static Error UnknownPermissions(string field, IEnumerable<string> unknown) =>
        Error.Validation(field, $"unknown permissions: {string.Join(", ", unknown)}", "unknown_permission");
}
