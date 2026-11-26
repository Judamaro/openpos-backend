// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Modules.Identity.Application.Auth;
using OpenPos.Modules.Identity.Application.Users;
using OpenPos.Web.Http;
using OpenPos.Web.Security;

namespace OpenPos.Modules.Identity.Infrastructure.Endpoints;

public sealed record LoginRequest(string Username, string Password, Guid? BranchId);

public sealed record PinLoginRequest(string? Username, Guid? UserId, string Pin);

public sealed record RefreshRequest(string RefreshToken);

public sealed record OverrideRequest(string SupervisorUsername, string Pin, string Permission, JsonElement? Context);

internal static class AuthEndpoints
{
    public const string DeviceTokenHeader = "X-Device-Token";

    public static void MapAuthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/auth").WithTags("Auth");

        group.MapPost("/login", async (LoginRequest body, HttpRequest request, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new LoginCommand(body.Username, body.Password, DeviceToken(request), body.BranchId), ct)).ToHttpResult())
            .WithSummary("Signs in with username and password (X-Device-Token optional: makes it a terminal session)")
            .AllowAnonymousPublic();

        group.MapPost("/pin-login", async (PinLoginRequest body, HttpRequest request, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PinLoginCommand(DeviceToken(request), body.Username, body.UserId, body.Pin), ct)).ToHttpResult())
            .WithSummary("Quick sign-in with a PIN; requires the X-Device-Token of an active terminal")
            .AllowAnonymousPublic();

        group.MapPost("/refresh", async (RefreshRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new RefreshCommand(body.RefreshToken), ct)).ToHttpResult())
            .WithSummary("Rotates the refresh token; a reused token revokes the whole session family")
            .AllowAnonymousPublic();

        group.MapPost("/logout", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new LogoutCommand(), ct)).ToHttpResult())
            .WithSummary("Revokes the current session")
            .RequireAuthenticatedUser()
            .AllowWhilePasswordChangePending();

        group.MapPost("/override", async (OverrideRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new OverrideCommand(body.SupervisorUsername, body.Pin, body.Permission, body.Context?.GetRawText()), ct)).ToHttpResult())
            .WithSummary("A supervisor authorizes one sensitive permission with their PIN; returns a single-use X-Override-Token valid 60 seconds")
            .RequireAuthenticatedUser();

        endpoints.MapGet("/terminals/current/cashiers", async (HttpRequest request, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListCashiersQuery(DeviceToken(request)), ct)).ToHttpResult(list => Results.Ok(new { data = list, next_cursor = (string?)null })))
            .WithTags("Terminals")
            .WithSummary("Cashiers of the branch of the terminal (name and avatar only); authenticated by X-Device-Token")
            .AllowAnonymousPublic();
    }

    private static string? DeviceToken(HttpRequest request) =>
        request.Headers[DeviceTokenHeader].ToString() is { Length: > 0 } token ? token : null;
}
