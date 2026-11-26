// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Application.Abstractions.Pagination;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Modules.Identity.Application.Abstractions;
using OpenPos.Modules.Identity.Domain;
using OpenPos.Modules.Organization.Contracts;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Identity.Application.Users;

public sealed record ListUsersQuery(string? Query, UserStatus? Status, int? Limit, string? Cursor) : IQuery<CursorPage<UserDto>>;

public sealed record GetUserQuery(Guid Id) : IQuery<UserDto>;

/// <summary>Cashiers of the branch of the terminal identified by the device token (CFG-03): names and avatars, never hashes.</summary>
public sealed record ListCashiersQuery(string? DeviceToken) : IQuery<IReadOnlyList<CashierDto>>;

/// <summary>Effective permissions of the caller in a branch (default: the branch of the token).</summary>
public sealed record GetMyPermissionsQuery(Guid? BranchId) : IQuery<MyPermissionsDto>;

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
    public async Task<Result<CursorPage<UserDto>>> Handle(ListUsersQuery query, CancellationToken cancellationToken) =>
        await readModel.SearchUsersAsync(query.Query, query.Status, PageLimits.Normalize(query.Limit), query.Cursor, cancellationToken);

    public async Task<Result<UserDto>> Handle(GetUserQuery query, CancellationToken cancellationToken) =>
        await readModel.GetUserAsync(query.Id, cancellationToken) is { } user ? user : Error.NotFound("User not found");

    public async Task<Result<IReadOnlyList<CashierDto>>> Handle(ListCashiersQuery query, CancellationToken cancellationToken)
    {
        var terminal = string.IsNullOrWhiteSpace(query.DeviceToken) ? null : await terminals.ResolveByDeviceTokenAsync(query.DeviceToken, cancellationToken);
        if (terminal is not { IsActive: true })
        {
            return Error.From(ErrorCodes.Unauthenticated, detail: "A valid X-Device-Token of an active terminal is required");
        }

        return Result<IReadOnlyList<CashierDto>>.Success(await readModel.ListCashiersAsync(terminal.BranchId, cancellationToken));
    }

    public async Task<Result<MyPermissionsDto>> Handle(GetMyPermissionsQuery query, CancellationToken cancellationToken)
    {
        if (actor.UserId is not { } userId || await users.GetAsync(userId, cancellationToken) is not { } user)
        {
            return Error.From(ErrorCodes.Unauthenticated);
        }

        var branchId = query.BranchId ?? actor.BranchId;
        if (query.BranchId is { } requested && await branches.GetAsync(requested, cancellationToken) is null)
        {
            return Error.Validation("branch_id", "unknown branch", "unknown_branch");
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
