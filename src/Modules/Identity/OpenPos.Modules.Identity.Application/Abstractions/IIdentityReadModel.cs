// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Abstractions;

/// <summary>Read side (Dapper) of users, roles and cashiers.</summary>
public interface IIdentityReadModel
{
    /// <summary>Loads one user.</summary>
    /// <param name="id">The user identifier.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The user, or null when it does not exist.</returns>
    Task<UserDto?> GetUserAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Searches users with cursor pagination.</summary>
    /// <param name="query">A text to look for in username, name and email, or null.</param>
    /// <param name="status">Restricts the result to one status, or null.</param>
    /// <param name="limit">The page size.</param>
    /// <param name="cursor">The cursor of the previous page, or null.</param>
    /// <param name="sort">The sort (<c>username</c>, <c>full_name</c>, <c>created_at</c>; <c>-</c> for descending), or null for the username.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A page of users, or <c>VALIDATION_FAILED</c> for an invalid <c>sort</c> or <c>cursor</c>.</returns>
    Task<Result<CursorPage<UserDto>>> SearchUsersAsync(string? query, UserStatus? status, int limit, string? cursor, string? sort, CancellationToken cancellationToken);

    /// <summary>Active, non-service users with a PIN who work in the branch, ordered by name. Never exposes hashes.</summary>
    /// <param name="branchId">The branch identifier.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The cashiers of the branch.</returns>
    Task<IReadOnlyList<CashierDto>> ListCashiersAsync(Guid branchId, CancellationToken cancellationToken);

    /// <summary>Loads one role.</summary>
    /// <param name="id">The role identifier.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The role, or null when it does not exist.</returns>
    Task<RoleDto?> GetRoleAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Lists every role.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The roles.</returns>
    Task<IReadOnlyList<RoleDto>> ListRolesAsync(CancellationToken cancellationToken);

    /// <summary>Lists the permission catalog.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The permissions.</returns>
    Task<IReadOnlyList<PermissionDto>> ListPermissionsAsync(CancellationToken cancellationToken);
}
