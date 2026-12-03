// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Endpoints;

/// <summary>Minimal API routes of the physical counts (INV-04).</summary>
internal static class StockCountEndpoints
{
    /// <summary>Maps the <c>/stock-counts</c> routes.</summary>
    /// <param name="endpoints">The route builder.</param>
    public static void MapStockCountEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var counts = endpoints.MapGroup("/stock-counts").WithTags("Stock counts");

        counts.MapPost("/", async (CreateStockCountRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CreateStockCountCommand(body.BranchId, body.Scope, body.VariantIds, body.Note), ct)).ToCreatedResult(count => $"/api/v1/stock-counts/{count.Id}"))
            .WithSummary("Opens a FULL or PARTIAL physical count (COUNT_ALREADY_OPEN when the branch already has one OPEN or SUBMITTED, BRANCH_INACTIVE)")
            .WithErrorCodes(ErrorCodes.CountAlreadyOpen, ErrorCodes.BranchInactive, ErrorCodes.NotTracked)
            .RequirePermission(PermissionCodes.InventoryAdjust);

        counts.MapGet("/", async (
                    [FromQuery(Name = "branch_id")] Guid? branchId,
                    [FromQuery(Name = "status")] string? status,
                    [FromQuery(Name = "limit")] int? limit,
                    [FromQuery(Name = "cursor")] string? cursor,
                    [FromQuery(Name = "sort")] string? sort,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new ListStockCountsQuery(branchId, status, limit, cursor, sort), ct)).ToHttpResult())
            .WithSummary("Counts of a branch, newest first; status=OPEN|SUBMITTED|POSTED|CANCELLED")
            .WithSort(StockCountQueries.CountSort.Description)
            .RequirePermission(PermissionCodes.InventoryRead);

        counts.MapGet("/{id:guid}", async (
                    Guid id,
                    [FromQuery(Name = "filter[difference]")] bool? difference,
                    [FromQuery(Name = "limit")] int? limit,
                    [FromQuery(Name = "cursor")] string? cursor,
                    [FromQuery(Name = "sort")] string? sort,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new GetStockCountQuery(id, difference ?? false, limit, cursor, sort), ct)).ToHttpResult())
            .WithSummary("A count with a page of its lines; while OPEN, expected quantities and differences are hidden from callers without inventory.count.approve (blind count); filter[difference]=true keeps the lines with a difference")
            .WithSort(StockCountQueries.LineSort.Description)
            .RequirePermission(PermissionCodes.InventoryRead);

        counts.MapPut("/{id:guid}/lines", async (Guid id, RecordCountLinesRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new RecordCountLinesCommand(id, body.Mode, [.. (body.Items ?? []).Select(item => new CountItemInput(item.VariantId, item.Code, item.Quantity))]),
                    ct)).ToHttpResult())
            .WithSummary("Records counted quantities, SET (replace) or ADD (sum), up to 500 items by variant_id or code; the expected quantity is the on_hand of that instant")
            .WithErrorCodes(ErrorCodes.CountNotEditable, ErrorCodes.NotTracked, ErrorCodes.InvalidQuantity, ErrorCodes.CodeNotFound, ErrorCodes.CodeAmbiguous)
            .RequirePermission(PermissionCodes.InventoryAdjust);

        counts.MapPost("/{id:guid}/submit", async (Guid id, SubmitCountRequest? body, OptionalExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SubmitStockCountCommand(id, body?.Uncounted, version.Value), ct)).ToHttpResult())
            .WithSummary("Sends an OPEN count to review; uncounted=IGNORE (default) or ZERO (uncounted variants count as 0). If-Match is optional")
            .WithErrorCodes(ErrorCodes.CountNotEditable)
            .RequirePermission(PermissionCodes.InventoryAdjust);

        counts.MapPost("/{id:guid}/reopen", async (Guid id, OptionalExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ReopenStockCountCommand(id, version.Value), ct)).ToHttpResult())
            .WithSummary("Returns a SUBMITTED count to OPEN. If-Match is optional")
            .WithErrorCodes(ErrorCodes.CountNotEditable)
            .RequirePermission(PermissionCodes.InventoryAdjust);

        counts.MapPost("/{id:guid}/post", async (Guid id, OptionalExpectedVersion version, IdempotencyKey key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PostStockCountCommand(id, version.Value, key.Value), ct)).ToHttpResult())
            .WithSummary("Posts a SUBMITTED count: one COUNT_ADJUST movement per line with a difference, atomically; above the adjustment approval threshold it needs inventory.count.approve or an override (COUNT_APPROVAL_REQUIRED). If-Match is optional")
            .WithErrorCodes(ErrorCodes.CountNotEditable, ErrorCodes.CountApprovalRequired)
            .RequirePermission(PermissionCodes.InventoryAdjust)
            .RequiresHandlerPermission(PermissionCodes.InventoryCountApprove)
            .WithIdempotencyKey();

        counts.MapPost("/{id:guid}/cancel", async (Guid id, OptionalExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CancelStockCountCommand(id, version.Value), ct)).ToHttpResult())
            .WithSummary("Cancels an OPEN or SUBMITTED count without touching the stock. If-Match is optional")
            .WithErrorCodes(ErrorCodes.CountNotEditable)
            .RequirePermission(PermissionCodes.InventoryAdjust);
    }
}
