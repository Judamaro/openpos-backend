// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Infrastructure.Endpoints;

/// <summary>Minimal API routes of the goods receipts (COM-03).</summary>
internal static class GoodsReceiptEndpoints
{
    /// <summary>Maps the <c>/goods-receipts</c> routes.</summary>
    /// <param name="endpoints">The route builder.</param>
    public static void MapGoodsReceiptEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var receipts = endpoints.MapGroup("/goods-receipts").WithTags("Goods receipts");

        receipts.MapPost("/", async (CreateGoodsReceiptRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new CreateGoodsReceiptCommand(
                        body.PurchaseOrderId,
                        body.SupplierId,
                        body.BranchId,
                        body.SupplierInvoiceNumber,
                        body.ReceivedAt,
                        body.Note,
                        body.Lines is null ? null : [.. body.Lines.Select(line => new ReceiptLineInput(line.PoLineId, line.VariantId, line.Quantity, line.UnitCost))]),
                    ct)).ToCreatedResult(receipt => $"/api/v1/goods-receipts/{receipt.Id}"))
            .WithSummary("Creates a DRAFT receipt against an APPROVED or PARTIALLY_RECEIVED order (lines omitted: everything pending at the order cost), or a direct one without purchase_order_id (needs purchasing.receipts.direct)")
            .WithErrorCodes(ErrorCodes.PoNotReceivable, ErrorCodes.SupplierInactive, ErrorCodes.BranchInactive, ErrorCodes.NotTracked, ErrorCodes.InvalidQuantity)
            .RequirePermission(PermissionCodes.PurchasingReceiptsCreate);

        receipts.MapGet("/", async (
                    [FromQuery(Name = "supplier_id")] Guid? supplierId,
                    [FromQuery(Name = "purchase_order_id")] Guid? purchaseOrderId,
                    [FromQuery(Name = "status")] string? status,
                    [FromQuery(Name = "limit")] int? limit,
                    [FromQuery(Name = "cursor")] string? cursor,
                    [FromQuery(Name = "sort")] string? sort,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new ListGoodsReceiptsQuery(supplierId, purchaseOrderId, status, limit, cursor, sort), ct)).ToHttpResult())
            .WithSummary("Goods receipts, newest first; status=DRAFT|POSTED|CANCELLED")
            .WithSort(GoodsReceiptQueries.ReceiptSort.Description)
            .RequirePermission(PermissionCodes.PurchasingSuppliersRead);

        receipts.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetGoodsReceiptQuery(id), ct)).ToHttpResult())
            .WithSummary("A goods receipt with its lines")
            .RequirePermission(PermissionCodes.PurchasingSuppliersRead);

        receipts.MapPut("/{id:guid}/lines", async (Guid id, ReplaceReceiptLinesRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new ReplaceReceiptLinesCommand(id, version.Value, [.. (body.Lines ?? []).Select(line => new ReceiptLineInput(line.PoLineId, line.VariantId, line.Quantity, line.UnitCost))]),
                    ct)).ToHttpResult())
            .WithSummary("Replaces the lines of a DRAFT receipt; requires If-Match")
            .WithErrorCodes(ErrorCodes.ReceiptNotEditable, ErrorCodes.NotTracked, ErrorCodes.InvalidQuantity)
            .RequirePermission(PermissionCodes.PurchasingReceiptsCreate)
            .WithIfMatch();

        receipts.MapPost("/{id:guid}/post", async (Guid id, OptionalExpectedVersion version, IdempotencyKey key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PostGoodsReceiptCommand(id, version.Value, key.Value), ct)).ToHttpResult())
            .WithSummary("Posts a DRAFT receipt: one PURCHASE_RECEIPT movement per line with quantity at the line cost (recalculates avg_cost), order quantities and status, supplier last cost and purchase_receipt.posted, in one transaction. More than pending needs purchasing.receipts.over_receive or an X-Override-Token (OVER_RECEIPT_NOT_ALLOWED). If-Match is optional")
            .WithErrorCodes(ErrorCodes.ReceiptNotEditable, ErrorCodes.PoNotReceivable, ErrorCodes.OverReceiptNotAllowed, ErrorCodes.SupplierInactive, ErrorCodes.BranchInactive, ErrorCodes.NotTracked)
            .RequirePermission(PermissionCodes.PurchasingReceiptsPost)
            .WithIdempotencyKey();

        receipts.MapPost("/{id:guid}/cancel", async (Guid id, OptionalExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CancelGoodsReceiptCommand(id, version.Value), ct)).ToHttpResult())
            .WithSummary("Cancels a DRAFT receipt; a posted receipt is corrected with a stock adjustment. If-Match is optional")
            .WithErrorCodes(ErrorCodes.ReceiptNotEditable)
            .RequirePermission(PermissionCodes.PurchasingReceiptsCreate);
    }
}
