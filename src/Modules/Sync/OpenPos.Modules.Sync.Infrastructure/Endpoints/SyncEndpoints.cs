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
            .WithSummary("The offline settings: ticket_block_size (default 200, 10 to 10000) and conflict_pii_retention_days (default 90, 7 to 3650); ETag carries the version")
            .RequirePermission(PermissionCodes.SettingsBranchesManage);

        endpoints.MapPatch("/settings/sync", async (SyncSettingsRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UpdateSyncSettingsCommand(version.Value, body.TicketBlockSize, body.ConflictPiiRetentionDays), ct)).ToHttpResult())
            .WithTags("Sync")
            .WithSummary("Updates the offline settings (audited): ticket_block_size 10 to 10000, conflict_pii_retention_days 7 to 3650; requires If-Match")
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

        endpoints.MapPost("/sync/push", async (HttpRequest request, PushRequest body, IDispatcher dispatcher, PushGate gate, CancellationToken ct) =>
            {
                // The slot is taken before anything leases a connection, so waiting pushes cannot exhaust the pool.
                using var slot = await gate.EnterAsync(ct);
                return slot is null
                    ? Result.Failure(SyncErrors.Busy(gate.RetryAfter)).ToHttpResult()
                    : (await dispatcher.Send(new PushCommand(request.Headers[DeviceTokenHeader].ToString(), body), ct)).ToHttpResult();
            })
            .WithTags("Sync")
            .WithSummary("The terminal pushes its offline queue (authenticated with X-Device-Token): 1 to 100 operations with a UUID v7 op_id, processed under a per-terminal lock ordered by op_id, each in its own transaction. Idempotent by op_id. Types: customer.created_offline, cash.movement_offline, sale.completed_offline. Returns one result per operation in the order sent: APPLIED, DUPLICATE, CONFLICT (applied, with a conflict_id) or REJECTED (with error code and detail; OPERATION_FAILED, an unexpected failure, is not stored and may be sent again; OP_ID_CONFLICT, the op_id belongs to another terminal). 503 SYNC_BUSY with Retry-After when the server has no free slot or the lock of the terminal stays held: send the same batch again")
            .WithErrorCodes(ErrorCodes.ValidationFailed, ErrorCodes.TerminalMismatch, ErrorCodes.Unauthenticated, ErrorCodes.SyncBusy, ErrorCodes.OpIdConflict)
            .AllowAnonymousPublic();

        endpoints.MapGet("/sync/pull", async (HttpRequest request, string? since, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new PullQuery(request.Headers[DeviceTokenHeader].ToString(), since), ct)).ToHttpResult())
            .WithTags("Sync")
            .WithSummary("The terminal pulls what changed on the server (authenticated with X-Device-Token): since is the opaque next_cursor of the last pull; the response has the catalog page, the customers changed, bundle_changed (users, permissions, PINs, methods or settings changed: ask for the bundle again), next_cursor and has_more (repeat with next_cursor while true)")
            .WithErrorCodes(ErrorCodes.ValidationFailed, ErrorCodes.Unauthenticated)
            .AllowAnonymousPublic();

        var conflicts = endpoints.MapGroup("/sync/conflicts").WithTags("Sync");

        conflicts.MapGet("/", async (
                    [FromQuery(Name = "status")] string? status,
                    [FromQuery(Name = "kind")] string? kind,
                    [FromQuery(Name = "terminal_id")] Guid? terminalId,
                    [FromQuery(Name = "limit")] int? limit,
                    [FromQuery(Name = "cursor")] string? cursor,
                    [FromQuery(Name = "sort")] string? sort,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new ListSyncConflictsQuery(status, kind, terminalId, limit, cursor, sort), ct)).ToHttpResult())
            .WithSummary("The sync conflict inbox: status=OPEN|RESOLVED, kind=TOTALS_MISMATCH|CUSTOMER_MISSING|COUPON_OVERUSE|CUSTOMER_DUPLICATE, terminal_id; newest first; overdue is true for an OPEN conflict older than 48 hours")
            .WithSort(SyncConflictQueries.ConflictSort.Description)
            .WithErrorCodes(ErrorCodes.ValidationFailed)
            .RequirePermission(PermissionCodes.SyncConflictsResolve);

        conflicts.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetSyncConflictQuery(id), ct)).ToHttpResult())
            .WithSummary("A sync conflict with what the client sent and what the server holds; the ETag carries the version")
            .WithErrorCodes(ErrorCodes.NotFound)
            .RequirePermission(PermissionCodes.SyncConflictsResolve);

        conflicts.MapPost("/{id:guid}/resolve", async (Guid id, ResolveSyncConflictRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ResolveSyncConflictCommand(id, version.Value, body.Resolution, body.MergeTargetId, body.Note), ct)).ToHttpResult())
            .WithSummary("Resolves a conflict (audited): TOTALS_MISMATCH, COUPON_OVERUSE and CUSTOMER_MISSING accept KEEP_CLIENT or DISCARD (they only close it); CUSTOMER_DUPLICATE accepts MERGE (merge_target_id, by default the existing customer), KEEP_CLIENT (gives it the phone) or KEEP_SERVER; note is required (500 characters at most); requires If-Match")
            .WithErrorCodes(ErrorCodes.ValidationFailed, ErrorCodes.NotFound, ErrorCodes.ResolutionNotAllowed, ErrorCodes.ConflictAlreadyResolved, ErrorCodes.MergeNotAllowed, ErrorCodes.PhoneTaken)
            .RequirePermission(PermissionCodes.SyncConflictsResolve)
            .WithIfMatch();

        endpoints.MapGet("/sync/bundle-key", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetBundleKeyQuery(), ct)).ToHttpResult())
            .WithTags("Sync")
            .WithSummary("The ECDSA P-256 public key (PEM) that verifies the offline bundles, for the terminal to pin when it is paired (SYNC_SIGNING_KEY_NOT_CONFIGURED)")
            .WithErrorCodes(ErrorCodes.SyncSigningKeyNotConfigured)
            .AllowAnonymousPublic();
    }
}
