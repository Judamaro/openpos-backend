// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Endpoints;

/// <summary>Body of <c>POST /auth/login</c>.</summary>
/// <param name="Username">The username.</param>
/// <param name="Password">The password.</param>
/// <param name="BranchId">The branch of a web session, or null for the main branch.</param>
public sealed record LoginRequest(string Username, string Password, Guid? BranchId);

/// <summary>Body of <c>POST /auth/pin-login</c>.</summary>
/// <param name="Username">The username, or null when <paramref name="UserId" /> is given.</param>
/// <param name="UserId">The user identifier, or null when <paramref name="Username" /> is given.</param>
/// <param name="Pin">The PIN.</param>
public sealed record PinLoginRequest(string? Username, Guid? UserId, string Pin);

/// <summary>Body of <c>POST /auth/refresh</c>.</summary>
/// <param name="RefreshToken">The refresh token to exchange.</param>
public sealed record RefreshRequest(string RefreshToken);

/// <summary>Body of <c>POST /auth/override</c>.</summary>
/// <param name="SupervisorUsername">The username of the supervisor.</param>
/// <param name="Pin">The PIN of the supervisor.</param>
/// <param name="Permission">The sensitive permission to authorize.</param>
/// <param name="Context">A free-form JSON context, or null.</param>
public sealed record OverrideRequest(string SupervisorUsername, string Pin, string Permission, JsonElement? Context);

/// <summary>Endpoints of authentication: login, PIN login, refresh, logout, supervisor override and the cashiers of a terminal.</summary>
internal static class AuthEndpoints
{
    /// <summary>Name of the header that carries the device token of a terminal.</summary>
    public const string DeviceTokenHeader = "X-Device-Token";

    /// <summary>Maps the authentication endpoints.</summary>
    /// <param name="endpoints">The route builder of the API.</param>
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
