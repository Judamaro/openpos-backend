// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.AspNetCore.Mvc;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Modules.Organization.Application.Terminals;
using OpenPos.SharedKernel;
using OpenPos.Web.Http;
using OpenPos.Web.Security;

namespace OpenPos.Modules.Organization.Infrastructure.Endpoints;

public sealed record PairTerminalRequest(string Code, string Name, string? Platform);

public sealed record HeartbeatRequest(string? AppVersion);

internal static class TerminalEndpoints
{
    public const string DeviceTokenHeader = "X-Device-Token";

    public static void MapTerminalEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/branches", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListBranchesQuery(), ct)).ToHttpResult(list => Results.Ok(new { data = list, next_cursor = (string?)null })))
            .WithTags("Branches").WithSummary("Branches")
            .RequirePermission(PermissionCodes.SettingsBranchesManage);

        endpoints.MapGet("/branches/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetBranchQuery(id), ct)).ToHttpResult())
            .WithTags("Branches").WithSummary("A branch")
            .RequirePermission(PermissionCodes.SettingsBranchesManage);

        endpoints.MapGet("/registers", async ([FromQuery(Name = "branch_id")] Guid? branchId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListRegistersQuery(branchId), ct)).ToHttpResult(list => Results.Ok(new { data = list, next_cursor = (string?)null })))
            .WithTags("Registers").WithSummary("Registers")
            .RequirePermission(PermissionCodes.SettingsBranchesManage);

        endpoints.MapGet("/registers/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetRegisterQuery(id), ct)).ToHttpResult())
            .WithTags("Registers").WithSummary("A register")
            .RequirePermission(PermissionCodes.SettingsBranchesManage);

        endpoints.MapPost("/registers/{id:guid}/pairing-codes", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CreatePairingCodeCommand(id), ct)).ToHttpResult())
            .WithTags("Registers").WithSummary("Issues an 8-character pairing code valid for 10 minutes")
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

        endpoints.MapPost("/terminals/{id:guid}/revoke", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new RevokeTerminalCommand(id), ct)).ToHttpResult())
            .WithTags("Terminals").WithSummary("Revokes the device token and every session of the terminal")
            .RequirePermission(PermissionCodes.SettingsBranchesManage);

        endpoints.MapPost("/terminals/current/heartbeat", async (HttpRequest request, HeartbeatRequest? body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new TerminalHeartbeatCommand(request.Headers[DeviceTokenHeader].ToString(), body?.AppVersion), ct)).ToHttpResult())
            .WithTags("Terminals").WithSummary("The terminal reports it is alive (authenticated with X-Device-Token)")
            .AllowAnonymousPublic();
    }
}
