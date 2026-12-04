// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Endpoints;

/// <summary>Minimal API routes of the transfers between branches (INV-05).</summary>
internal static class StockTransferEndpoints
{
    /// <summary>Maps the <c>/stock-transfers</c> routes.</summary>
    /// <param name="endpoints">The route builder.</param>
    public static void MapStockTransferEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var transfers = endpoints.MapGroup("/stock-transfers").WithTags("Stock transfers");

        transfers.MapPost("/", async (CreateTransferRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new CreateStockTransferCommand(body.FromBranchId, body.ToBranchId, body.Note, [.. (body.Lines ?? []).Select(line => new TransferLineInput(line.VariantId, line.Quantity))]),
                    ct)).ToCreatedResult(transfer => $"/api/v1/stock-transfers/{transfer.Id}"))
            .WithSummary("Creates a DRAFT transfer between two active branches (TRANSFER_SAME_BRANCH, BRANCH_INACTIVE, NOT_TRACKED); repeated variants are merged, up to 500 lines")
            .WithErrorCodes(ErrorCodes.TransferSameBranch, ErrorCodes.BranchInactive, ErrorCodes.NotTracked, ErrorCodes.InvalidQuantity)
            .RequirePermission(PermissionCodes.InventoryTransferDispatch);

        transfers.MapGet("/", async (
                    [FromQuery(Name = "branch_id")] Guid? branchId,
                    [FromQuery(Name = "direction")] string? direction,
                    [FromQuery(Name = "status")] string? status,
                    [FromQuery(Name = "limit")] int? limit,
                    [FromQuery(Name = "cursor")] string? cursor,
                    [FromQuery(Name = "sort")] string? sort,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new ListStockTransfersQuery(branchId, direction, status, limit, cursor, sort), ct)).ToHttpResult())
            .WithSummary("Transfers of a branch (branch_id defaults to the token's branch), newest first; direction=IN (destination) or OUT (origin); status=DRAFT|DISPATCHED|RECEIVED|CANCELLED")
            .WithSort(StockTransferQueries.TransferSort.Description)
            .RequirePermission(PermissionCodes.InventoryRead);

        transfers.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetStockTransferQuery(id), ct)).ToHttpResult())
            .WithSummary("A transfer with its lines")
            .RequirePermission(PermissionCodes.InventoryRead);

        transfers.MapPut("/{id:guid}/lines", async (Guid id, ReplaceTransferLinesRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new ReplaceTransferLinesCommand(id, version.Value, [.. (body.Lines ?? []).Select(line => new TransferLineInput(line.VariantId, line.Quantity))]),
                    ct)).ToHttpResult())
            .WithSummary("Replaces the lines of a DRAFT transfer; requires If-Match")
            .WithErrorCodes(ErrorCodes.TransferNotEditable, ErrorCodes.NotTracked, ErrorCodes.InvalidQuantity)
            .RequirePermission(PermissionCodes.InventoryTransferDispatch)
            .WithIfMatch();

        transfers.MapPost("/{id:guid}/dispatch", async (Guid id, OptionalExpectedVersion version, IdempotencyKey key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DispatchStockTransferCommand(id, version.Value, key.Value), ct)).ToHttpResult())
            .WithSummary("Dispatches a DRAFT transfer: one TRANSFER_OUT per line at the origin's average cost, atomically (INSUFFICIENT_STOCK lists the variants). If-Match is optional")
            .WithErrorCodes(ErrorCodes.TransferNotEditable, ErrorCodes.InsufficientStock, ErrorCodes.BranchInactive)
            .RequirePermission(PermissionCodes.InventoryTransferDispatch)
            .WithIdempotencyKey();

        transfers.MapPost("/{id:guid}/receive", async (Guid id, ReceiveTransferRequest? body, OptionalExpectedVersion version, IdempotencyKey key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new ReceiveStockTransferCommand(id, [.. (body?.Lines ?? []).Select(line => new TransferReceiptInput(line.LineId, line.QuantityReceived))], version.Value, key.Value),
                    ct)).ToHttpResult())
            .WithSummary("Receives a DISPATCHED transfer once: one TRANSFER_IN per line received at the dispatch cost; omitted lines are received in full; a shortfall marks has_discrepancy and publishes stock.transfer_discrepancy. If-Match is optional")
            .WithErrorCodes(ErrorCodes.TransferNotEditable, ErrorCodes.TransferOverReceipt)
            .RequirePermission(PermissionCodes.InventoryTransferReceive)
            .WithIdempotencyKey();

        transfers.MapPost("/{id:guid}/cancel", async (Guid id, OptionalExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CancelStockTransferCommand(id, version.Value), ct)).ToHttpResult())
            .WithSummary("Cancels a DRAFT transfer; a dispatch cannot be cancelled (it is returned with another transfer). If-Match is optional")
            .WithErrorCodes(ErrorCodes.TransferNotEditable)
            .RequirePermission(PermissionCodes.InventoryTransferDispatch);
    }
}
