// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.AspNetCore.Mvc;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Modules.Identity.Application;
using OpenPos.Modules.Identity.Application.Roles;
using OpenPos.Modules.Identity.Application.Users;
using OpenPos.Modules.Identity.Domain;
using OpenPos.SharedKernel;
using OpenPos.Web.Http;
using OpenPos.Web.Security;

namespace OpenPos.Modules.Identity.Infrastructure.Endpoints;

public sealed record CreateUserRequest(
    string Username,
    string FullName,
    string? Email,
    string? Password,
    string? Pin,
    bool? IsServiceAccount,
    bool? MustChangePassword,
    IReadOnlyList<RoleAssignmentInput>? Roles);

public sealed record UpdateUserRequest(string? FullName, string? Email, string? AvatarUrl);

public sealed record ResetPasswordRequest(string? Password);

public sealed record ResetPinRequest(string? Pin);

public sealed record SetUserRolesRequest(IReadOnlyList<RoleAssignmentInput> Roles);

public sealed record ChangePasswordRequest(string Current, string New);

public sealed record CreateRoleRequest(string Code, string? Name, RoleLimitValues? Limits, IReadOnlyList<string>? Permissions, string? CloneFrom);

public sealed record UpdateRoleRequest(string? Name, RoleLimitValues? Limits, IReadOnlyList<string>? Permissions);

internal static class UserEndpoints
{
    public static void MapUserEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var users = endpoints.MapGroup("/users").WithTags("Users");

        users.MapGet("/", async (
                    [FromQuery(Name = "q")] string? query,
                    [FromQuery(Name = "filter[status]")] string? status,
                    [FromQuery(Name = "limit")] int? limit,
                    [FromQuery(Name = "cursor")] string? cursor,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new ListUsersQuery(query, ParseStatus(status), limit, cursor), ct)).ToHttpResult())
            .WithSummary("Lists users (cursor pagination; q searches username and name; filter[status]=active|locked|disabled)")
            .RequirePermission(PermissionCodes.UsersRead);

        users.MapPost("/", async (CreateUserRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new CreateUserCommand(body.Username, body.FullName, body.Email, body.Password, body.Pin, body.IsServiceAccount ?? false, body.MustChangePassword, body.Roles),
                    ct)).ToCreatedResult(user => $"/api/v1/users/{user.Id}"))
            .WithSummary("Creates a user (optionally with role assignments, a PIN, or as a service account)")
            .RequirePermission(PermissionCodes.UsersCreate);

        users.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetUserQuery(id), ct)).ToHttpResult())
            .WithSummary("A user")
            .RequirePermission(PermissionCodes.UsersRead);

        users.MapPatch("/{id:guid}", async (Guid id, UpdateUserRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UpdateUserCommand(id, version.Value, body.FullName, body.Email, body.AvatarUrl), ct)).ToHttpResult())
            .WithSummary("Updates a user's profile; requires If-Match")
            .RequirePermission(PermissionCodes.UsersUpdate)
            .WithIfMatch();

        users.MapPost("/{id:guid}/disable", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DisableUserCommand(id), ct)).ToHttpResult())
            .WithSummary("Disables a user (LAST_ADMIN when it is the last active administrator)")
            .RequirePermission(PermissionCodes.UsersUpdate);

        users.MapPost("/{id:guid}/enable", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new EnableUserCommand(id), ct)).ToHttpResult())
            .WithSummary("Enables a disabled user")
            .RequirePermission(PermissionCodes.UsersUpdate);

        users.MapPost("/{id:guid}/reset-password", async (Guid id, ResetPasswordRequest? body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ResetPasswordCommand(id, body?.Password), ct)).ToHttpResult())
            .WithSummary("Resets the password (sets must_change_password and revokes sessions); a temporary password is generated when none is given")
            .RequirePermission(PermissionCodes.UsersUpdate);

        users.MapPost("/{id:guid}/reset-pin", async (Guid id, ResetPinRequest? body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ResetPinCommand(id, body?.Pin), ct)).ToHttpResult())
            .WithSummary("Sets the PIN of a user (4 to 6 digits, not trivial, unique within the branch) or clears it")
            .RequirePermission(PermissionCodes.UsersUpdate);

        users.MapPost("/{id:guid}/unlock", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UnlockUserCommand(id), ct)).ToHttpResult())
            .WithSummary("Unlocks a locked account")
            .RequirePermission(PermissionCodes.UsersUpdate);

        users.MapPut("/{id:guid}/roles", async (Guid id, SetUserRolesRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SetUserRolesCommand(id, body.Roles), ct)).ToHttpResult())
            .WithSummary("Replaces the role assignments of a user (role by id or code, branch_id null = all branches)")
            .RequirePermission(PermissionCodes.UsersUpdate);

        var roles = endpoints.MapGroup("/roles").WithTags("Roles");

        roles.MapGet("/", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListRolesQuery(), ct)).ToHttpResult(list => Results.Ok(new { data = list, next_cursor = (string?)null })))
            .WithSummary("Lists roles with their permissions and limits")
            .RequirePermission(PermissionCodes.RolesRead);

        roles.MapPost("/", async (CreateRoleRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CreateRoleCommand(body.Code, body.Name, body.Limits, body.Permissions, body.CloneFrom), ct)).ToCreatedResult(role => $"/api/v1/roles/{role.Id}"))
            .WithSummary("Creates a role, or clones one with clone_from (role id or code)")
            .RequirePermission(PermissionCodes.RolesManage);

        roles.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetRoleQuery(id), ct)).ToHttpResult())
            .WithSummary("A role")
            .RequirePermission(PermissionCodes.RolesRead);

        roles.MapPatch("/{id:guid}", async (Guid id, UpdateRoleRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UpdateRoleCommand(id, version.Value, body.Name, body.Limits, body.Permissions), ct)).ToHttpResult())
            .WithSummary("Updates a role (name, limits, complete permission set); requires If-Match. The admin role is immutable")
            .RequirePermission(PermissionCodes.RolesManage)
            .WithIfMatch();

        roles.MapDelete("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DeleteRoleCommand(id), ct)).ToHttpResult())
            .WithSummary("Deletes a custom role; system roles cannot be deleted")
            .RequirePermission(PermissionCodes.RolesManage);

        endpoints.MapGet("/permissions", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListPermissionsQuery(), ct)).ToHttpResult(list => Results.Ok(new { data = list, next_cursor = (string?)null })))
            .WithTags("Roles")
            .WithSummary("The permission catalog (Annex A)")
            .RequirePermission(PermissionCodes.RolesRead);

        endpoints.MapGet("/me/permissions", async ([FromQuery(Name = "branch_id")] Guid? branchId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetMyPermissionsQuery(branchId), ct)).ToHttpResult())
            .WithTags("Users")
            .WithSummary("Effective permissions and limits of the caller in a branch (default: the branch of the token)")
            .RequireAuthenticatedUser()
            .AllowWhilePasswordChangePending();

        endpoints.MapPost("/me/password", async (ChangePasswordRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ChangeOwnPasswordCommand(body.Current, body.New), ct)).ToHttpResult())
            .WithTags("Users")
            .WithSummary("Changes the caller's password")
            .RequireAuthenticatedUser()
            .AllowWhilePasswordChangePending();
    }

    private static UserStatus? ParseStatus(string? status) => status?.Trim().ToLowerInvariant() switch
    {
        "active" => UserStatus.Active,
        "locked" => UserStatus.Locked,
        "disabled" => UserStatus.Disabled,
        _ => null,
    };
}
