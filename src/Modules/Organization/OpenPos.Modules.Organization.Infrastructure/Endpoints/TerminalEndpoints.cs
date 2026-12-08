// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Endpoints;

/// <summary>Minimal API routes of branches, registers and terminals.</summary>
internal static class TerminalEndpoints
{
    /// <summary>Header that carries the device token of a terminal.</summary>
    public const string DeviceTokenHeader = "X-Device-Token";

    /// <summary>Maps the branch, register and terminal routes.</summary>
    /// <param name="endpoints">The route builder.</param>
    public static void MapTerminalEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/branches", async ([FromQuery(Name = "status")] string? status, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListBranchesQuery(status), ct)).ToHttpResult(list => Results.Ok(new { data = list, next_cursor = (string?)null })))
            .WithTags("Branches").WithSummary("Branches; status=ACTIVE|INACTIVE filters them")
            .RequirePermission(PermissionCodes.SettingsBranchesManage);

        endpoints.MapGet("/branches/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetBranchQuery(id), ct)).ToHttpResult())
            .WithTags("Branches").WithSummary("A branch")
            .RequirePermission(PermissionCodes.SettingsBranchesManage);

        endpoints.MapGet("/registers", async ([FromQuery(Name = "branch_id")] Guid? branchId, [FromQuery(Name = "status")] string? status, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListRegistersQuery(branchId, status), ct)).ToHttpResult(list => Results.Ok(new { data = list, next_cursor = (string?)null })))
            .WithTags("Registers").WithSummary("Registers; branch_id and status=ACTIVE|INACTIVE filter them")
            .RequirePermission(PermissionCodes.SettingsBranchesManage);

        endpoints.MapGet("/registers/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetRegisterQuery(id), ct)).ToHttpResult())
            .WithTags("Registers").WithSummary("A register")
            .RequirePermission(PermissionCodes.SettingsBranchesManage);

        endpoints.MapPost("/registers/{id:guid}/pairing-codes", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CreatePairingCodeCommand(id), ct)).ToHttpResult())
            .WithTags("Registers").WithSummary("Issues an 8-character pairing code valid for 10 minutes (REGISTER_INACTIVE when the register or its branch is inactive)")
            .RequirePermission(PermissionCodes.SettingsBranchesManage);

        endpoints.MapGet("/terminals", async ([FromQuery(Name = "register_id")] Guid? registerId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListTerminalsQuery(registerId), ct)).ToHttpResult(list => Results.Ok(new { data = list, next_cursor = (string?)null })))
            .WithTags("Terminals").WithSummary("Terminals")
            .RequirePermission(PermissionCodes.SettingsBranchesManage);

        endpoints.MapGet("/terminals/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetTerminalQuery(id), ct)).ToHttpResult())
            .WithTags("Terminals").WithSummary("A terminal")
            .RequirePermission(PermissionCodes.SettingsBranchesManage);

        endpoints.MapPost("/terminals/pair", async (PairTerminalRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PairTerminalCommand(body.Code, body.Name, body.Platform), ct)).ToHttpResult())
            .WithTags("Terminals").WithSummary("Exchanges a pairing code for a terminal identity; the device token is shown once")
            .AllowAnonymousPublic();

        endpoints.MapPatch("/terminals/{id:guid}", async (Guid id, RenameTerminalRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new RenameTerminalCommand(id, version.Value, body.Name), ct)).ToHttpResult())
            .WithTags("Terminals").WithSummary("Renames a terminal; requires If-Match")
            .RequirePermission(PermissionCodes.SettingsBranchesManage)
            .WithIfMatch();

        endpoints.MapPost("/terminals/{id:guid}/revoke", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new RevokeTerminalCommand(id), ct)).ToHttpResult())
            .WithTags("Terminals").WithSummary("Revokes the device token and every session of the terminal")
            .RequirePermission(PermissionCodes.SettingsBranchesManage);

        endpoints.MapPost("/terminals/current/heartbeat", async (HttpRequest request, HeartbeatRequest? body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new TerminalHeartbeatCommand(request.Headers[DeviceTokenHeader].ToString(), body?.AppVersion, body is null ? null : new HeartbeatReport(body.ClientTime, body.PendingOperations, body.OldestPendingAt)), ct)).ToHttpResult())
            .WithTags("Terminals").WithSummary("The terminal reports it is alive (authenticated with X-Device-Token); optional client_time, pending_operations (zero or greater) and oldest_pending_at are stored, and the answer carries clock_skew_ms (client_time minus server time)")
            .WithErrorCodes(ErrorCodes.ValidationFailed, ErrorCodes.Unauthenticated)
            .AllowAnonymousPublic();
    }
}
