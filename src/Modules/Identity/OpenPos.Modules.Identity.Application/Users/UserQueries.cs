// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Users;

/// <summary>Searches users with cursor pagination.</summary>
/// <param name="Query">A text to look for in username, name and email, or null.</param>
/// <param name="Status">Restricts the result to one status, or null.</param>
/// <param name="Limit">The page size, or null for the default.</param>
/// <param name="Cursor">The cursor of the previous page, or null.</param>
/// <param name="Sort">The sort (<c>username</c>, <c>full_name</c>, <c>created_at</c>; <c>-</c> for descending), or null for the username.</param>
public sealed record ListUsersQuery(string? Query, UserStatus? Status, int? Limit, string? Cursor, string? Sort = null) : IQuery<CursorPage<UserDto>>;

/// <summary>Gets one user.</summary>
/// <param name="Id">The user identifier.</param>
public sealed record GetUserQuery(Guid Id) : IQuery<UserDto>;

/// <summary>Cashiers of the branch of the terminal identified by the device token (CFG-03): names and avatars, never hashes.</summary>
/// <param name="DeviceToken">The device token of the terminal.</param>
public sealed record ListCashiersQuery(string? DeviceToken) : IQuery<IReadOnlyList<CashierDto>>;

/// <summary>Effective permissions of the caller in a branch (default: the branch of the token).</summary>
/// <param name="BranchId">The branch to resolve the permissions in, or null for the branch of the token.</param>
public sealed record GetMyPermissionsQuery(Guid? BranchId) : IQuery<MyPermissionsDto>;

/// <summary>Handlers of the user queries.</summary>
/// <param name="readModel">The read model.</param>
/// <param name="terminals">Resolves the device token of a terminal.</param>
/// <param name="branches">Resolves branches.</param>
/// <param name="permissions">Resolves effective permissions.</param>
/// <param name="users">The user repository.</param>
/// <param name="actor">The current actor.</param>
internal sealed class UserQueryHandlers(
    IIdentityReadModel readModel,
    ITerminalDirectory terminals,
    IBranchDirectory branches,
    IPermissionResolver permissions,
    IUserRepository users,
    ICurrentActor actor) :
    IQueryHandler<ListUsersQuery, CursorPage<UserDto>>,
    IQueryHandler<GetUserQuery, UserDto>,
    IQueryHandler<ListCashiersQuery, IReadOnlyList<CashierDto>>,
    IQueryHandler<GetMyPermissionsQuery, MyPermissionsDto>
{
    /// <inheritdoc />
    public async Task<Result<CursorPage<UserDto>>> Handle(ListUsersQuery query, CancellationToken cancellationToken) =>
        await readModel.SearchUsersAsync(query.Query, query.Status, PageLimits.Normalize(query.Limit), query.Cursor, query.Sort, cancellationToken);

    /// <inheritdoc />
    public async Task<Result<UserDto>> Handle(GetUserQuery query, CancellationToken cancellationToken) =>
        await readModel.GetUserAsync(query.Id, cancellationToken) is { } user ? user : UserErrors.NotFound();

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<CashierDto>>> Handle(ListCashiersQuery query, CancellationToken cancellationToken)
    {
        var terminal = string.IsNullOrWhiteSpace(query.DeviceToken) ? null : await terminals.ResolveByDeviceTokenAsync(query.DeviceToken, cancellationToken);
        if (terminal is not { IsActive: true })
        {
            return AuthErrors.DeviceTokenRequired();
        }

        return Result<IReadOnlyList<CashierDto>>.Success(await readModel.ListCashiersAsync(terminal.BranchId, cancellationToken));
    }

    /// <inheritdoc />
    public async Task<Result<MyPermissionsDto>> Handle(GetMyPermissionsQuery query, CancellationToken cancellationToken)
    {
        if (actor.UserId is not { } userId || await users.GetAsync(userId, cancellationToken) is not { } user)
        {
            return AuthErrors.Unauthenticated();
        }

        var branchId = query.BranchId ?? actor.BranchId;
        if (query.BranchId is { } requested && await branches.GetAsync(requested, cancellationToken) is null)
        {
            return UserErrors.UnknownBranch("branch_id");
        }

        var effective = await permissions.ResolveAsync(user.Id, branchId, user.PermVersion, cancellationToken);
        return new MyPermissionsDto(
            branchId,
            effective.Permissions.Order(StringComparer.Ordinal).ToList(),
            new RoleLimitValues(effective.Limits.MaxDiscountPercent, effective.Limits.MaxVoidAmount),
            user.PermVersion,
            user.MustChangePassword);
    }
}
