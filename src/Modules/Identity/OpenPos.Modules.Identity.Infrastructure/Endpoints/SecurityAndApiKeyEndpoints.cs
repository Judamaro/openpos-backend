// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.AspNetCore.Mvc;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Modules.Identity.Application.ApiKeys;
using OpenPos.Modules.Identity.Application.Settings;
using OpenPos.SharedKernel;
using OpenPos.Web.Http;
using OpenPos.Web.Security;

namespace OpenPos.Modules.Identity.Infrastructure.Endpoints;

public sealed record UpdateSecuritySettingsRequest(int MinLength, int LockoutThreshold, int LockoutWindowMinutes, int LockoutDurationMinutes, bool Require2faForAdmins);

public sealed record CreateApiKeyRequest(string Name, Guid UserId, IReadOnlyList<string>? Scopes, DateTimeOffset? ExpiresAt);

public sealed record UpdateApiKeyRequest(string? Name, IReadOnlyList<string>? Scopes, DateTimeOffset? ExpiresAt, bool? ClearExpiry);

internal static class SecurityAndApiKeyEndpoints
{
    public static void MapSecurityAndApiKeyEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var settings = endpoints.MapGroup("/settings/security").WithTags("Settings");

        settings.MapGet("/", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetSecuritySettingsQuery(), ct)).ToHttpResult())
            .WithSummary("Reads the password and lockout policy")
            .RequirePermission(PermissionCodes.SettingsSecurityManage);

        settings.MapPut("/", async (UpdateSecuritySettingsRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new UpdateSecuritySettingsCommand(version.Value, body.MinLength, body.LockoutThreshold, body.LockoutWindowMinutes, body.LockoutDurationMinutes, body.Require2faForAdmins),
                    ct)).ToHttpResult())
            .WithSummary("Replaces the password and lockout policy; requires If-Match")
            .RequirePermission(PermissionCodes.SettingsSecurityManage)
            .WithIfMatch();

        var keys = endpoints.MapGroup("/api-keys").WithTags("ApiKeys");

        keys.MapGet("/", async ([FromQuery(Name = "user_id")] Guid? userId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListApiKeysQuery(userId), ct)).ToHttpResult(list => Results.Ok(new { data = list, next_cursor = (string?)null })))
            .WithSummary("Lists API keys (never the secret)")
            .RequirePermission(PermissionCodes.IntegrationsApiKeysManage);

        keys.MapPost("/", async (CreateApiKeyRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CreateApiKeyCommand(body.Name, body.UserId, body.Scopes, body.ExpiresAt), ct)).ToCreatedResult(created => $"/api/v1/api-keys/{created.Key.Id}"))
            .WithSummary("Creates an API key for a service account; the key (pos_sk_<id>_<secret>) is shown only in this response")
            .RequirePermission(PermissionCodes.IntegrationsApiKeysManage);

        keys.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetApiKeyQuery(id), ct)).ToHttpResult())
            .WithSummary("An API key")
            .RequirePermission(PermissionCodes.IntegrationsApiKeysManage);

        keys.MapPatch("/{id:guid}", async (Guid id, UpdateApiKeyRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UpdateApiKeyCommand(id, version.Value, body.Name, body.Scopes, body.ExpiresAt, body.ClearExpiry ?? false), ct)).ToHttpResult())
            .WithSummary("Updates name, scopes or expiry of an API key; requires If-Match")
            .RequirePermission(PermissionCodes.IntegrationsApiKeysManage)
            .WithIfMatch();

        keys.MapPost("/{id:guid}/revoke", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new RevokeApiKeyCommand(id), ct)).ToHttpResult())
            .WithSummary("Revokes an API key (API_KEY_REVOKED from then on)")
            .RequirePermission(PermissionCodes.IntegrationsApiKeysManage);
    }
}
