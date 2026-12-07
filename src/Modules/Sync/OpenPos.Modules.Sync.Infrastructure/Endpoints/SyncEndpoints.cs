// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Endpoints;

/// <summary>Minimal API routes of the offline support: settings, ticket blocks, the signed bundle and its public key (OFF-01).</summary>
internal static class SyncEndpoints
{
    /// <summary>Header that carries the device token of a terminal.</summary>
    public const string DeviceTokenHeader = "X-Device-Token";

    /// <summary>Maps the Sync routes.</summary>
    /// <param name="endpoints">The route builder.</param>
    public static void MapSyncEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/settings/sync", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetSyncSettingsQuery(), ct)).ToHttpResult())
            .WithTags("Sync")
            .WithSummary("The offline settings: ticket_block_size (default 200, 10 to 10000); ETag carries the version")
            .RequirePermission(PermissionCodes.SettingsBranchesManage);

        endpoints.MapPatch("/settings/sync", async (SyncSettingsRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UpdateSyncSettingsCommand(version.Value, body.TicketBlockSize), ct)).ToHttpResult())
            .WithTags("Sync")
            .WithSummary("Updates the offline settings (audited): ticket_block_size 10 to 10000; requires If-Match")
            .WithErrorCodes(ErrorCodes.ValidationFailed)
            .RequirePermission(PermissionCodes.SettingsBranchesManage)
            .WithIfMatch();

        endpoints.MapPost("/terminals/current/ticket-blocks", async (HttpRequest request, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ReserveTicketBlockCommand(request.Headers[DeviceTokenHeader].ToString()), ct))
                    .ToHttpResult(block => Results.Json(block, statusCode: StatusCodes.Status201Created)))
            .WithTags("Sync")
            .WithSummary("The terminal reserves a block of ticket_block_size consecutive ticket numbers of its register to sell offline (authenticated with X-Device-Token); at most 2 blocks that are not used up (TICKET_BLOCK_LIMIT)")
            .WithErrorCodes(ErrorCodes.TicketBlockLimit, ErrorCodes.Unauthenticated)
            .AllowAnonymousPublic();

        endpoints.MapGet("/terminals/current/offline-bundle", async (HttpRequest request, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new IssueOfflineBundleCommand(request.Headers[DeviceTokenHeader].ToString()), ct)).ToHttpResult())
            .WithTags("Sync")
            .WithSummary("The signed offline bundle (authenticated with X-Device-Token): bundle is a JSON string with terminal, business settings, payment methods, users with PIN hash and permissions, and the catalog cursor; signature is base64 ECDSA P-256 / SHA-256 over the UTF-8 bytes of bundle; valid for 24 hours (SYNC_SIGNING_KEY_NOT_CONFIGURED)")
            .WithErrorCodes(ErrorCodes.SyncSigningKeyNotConfigured, ErrorCodes.Unauthenticated)
            .AllowAnonymousPublic();

        endpoints.MapGet("/sync/bundle-key", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetBundleKeyQuery(), ct)).ToHttpResult())
            .WithTags("Sync")
            .WithSummary("The ECDSA P-256 public key (PEM) that verifies the offline bundles, for the terminal to pin when it is paired (SYNC_SIGNING_KEY_NOT_CONFIGURED)")
            .WithErrorCodes(ErrorCodes.SyncSigningKeyNotConfigured)
            .AllowAnonymousPublic();
    }
}
