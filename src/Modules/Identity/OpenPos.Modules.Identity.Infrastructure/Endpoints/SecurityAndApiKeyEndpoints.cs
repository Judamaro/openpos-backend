// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Endpoints;

/// <summary>Body of <c>PUT /settings/security</c>.</summary>
/// <param name="MinLength">The minimum password length.</param>
/// <param name="LockoutThreshold">The failed attempts that lock an account.</param>
/// <param name="LockoutWindowMinutes">The window in which failures are counted.</param>
/// <param name="LockoutDurationMinutes">The duration of the first lock.</param>
/// <param name="Require2faForAdmins">Whether administrators must use a second factor.</param>
public sealed record UpdateSecuritySettingsRequest(int MinLength, int LockoutThreshold, int LockoutWindowMinutes, int LockoutDurationMinutes, bool Require2faForAdmins);

/// <summary>Body of <c>POST /api-keys</c>.</summary>
/// <param name="Name">The display name of the key.</param>
/// <param name="UserId">The service account that owns the key.</param>
/// <param name="Scopes">The permission codes the key is restricted to, or null.</param>
/// <param name="ExpiresAt">The expiry, or null.</param>
public sealed record CreateApiKeyRequest(string Name, Guid UserId, IReadOnlyList<string>? Scopes, DateTimeOffset? ExpiresAt);

/// <summary>Body of <c>PATCH /api-keys/{id}</c>.</summary>
/// <param name="Name">The new name, or null to keep it.</param>
/// <param name="Scopes">The new scopes, or null to keep them.</param>
/// <param name="ExpiresAt">The new expiry, or null to keep it.</param>
/// <param name="ClearExpiry">Whether to remove the expiry.</param>
public sealed record UpdateApiKeyRequest(string? Name, IReadOnlyList<string>? Scopes, DateTimeOffset? ExpiresAt, bool? ClearExpiry);

/// <summary>Endpoints of the security policy and of API keys.</summary>
internal static class SecurityAndApiKeyEndpoints
{
    /// <summary>Maps the security policy and API key endpoints.</summary>
    /// <param name="endpoints">The route builder of the API.</param>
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
