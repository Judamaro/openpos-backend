// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Infrastructure.Endpoints;

/// <summary>Minimal API routes of the purchase orders (COM-02).</summary>
internal static class PurchaseOrderEndpoints
{
    /// <summary>Maps the <c>/purchase-orders</c> routes.</summary>
    /// <param name="endpoints">The route builder.</param>
    public static void MapPurchaseOrderEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var orders = endpoints.MapGroup("/purchase-orders").WithTags("Purchase orders");

        orders.MapPost("/", async (CreatePurchaseOrderRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new CreatePurchaseOrderCommand(body.SupplierId, body.BranchId, body.ExpectedAt, body.Note, [.. (body.Lines ?? []).Select(line => new PurchaseLineInput(line.VariantId, line.QuantityOrdered, line.UnitCost))]),
                    ct)).ToCreatedResult(order => $"/api/v1/purchase-orders/{order.Id}"))
            .WithSummary("Creates a DRAFT order for an active supplier and branch; lines without unit_cost take the supplier's last cost, else the catalog cost (SUPPLIER_INACTIVE, BRANCH_INACTIVE, NOT_TRACKED)")
            .WithErrorCodes(ErrorCodes.SupplierInactive, ErrorCodes.BranchInactive, ErrorCodes.NotTracked, ErrorCodes.InvalidQuantity)
            .RequirePermission(PermissionCodes.PurchasingOrdersManage);

        orders.MapGet("/", async (
                    [FromQuery(Name = "supplier_id")] Guid? supplierId,
                    [FromQuery(Name = "branch_id")] Guid? branchId,
                    [FromQuery(Name = "status")] string? status,
                    [FromQuery(Name = "limit")] int? limit,
                    [FromQuery(Name = "cursor")] string? cursor,
                    [FromQuery(Name = "sort")] string? sort,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new ListPurchaseOrdersQuery(supplierId, branchId, status, limit, cursor, sort), ct)).ToHttpResult())
            .WithSummary("Purchase orders, newest first; status=DRAFT|APPROVED|PARTIALLY_RECEIVED|RECEIVED|CANCELLED|CLOSED")
            .WithSort(PurchaseOrderQueries.OrderSort.Description)
            .RequirePermission(PermissionCodes.PurchasingSuppliersRead);

        orders.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetPurchaseOrderQuery(id), ct)).ToHttpResult())
            .WithSummary("A purchase order with its lines")
            .RequirePermission(PermissionCodes.PurchasingSuppliersRead);

        orders.MapPatch("/{id:guid}", async (Guid id, UpdatePurchaseOrderRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UpdatePurchaseOrderCommand(id, version.Value, body.SupplierId, body.BranchId, body.ExpectedAt, body.Note), ct)).ToHttpResult())
            .WithSummary("Changes the header of a DRAFT order (a field that is not sent stays); requires If-Match")
            .WithErrorCodes(ErrorCodes.PoNotEditable, ErrorCodes.SupplierInactive, ErrorCodes.BranchInactive)
            .RequirePermission(PermissionCodes.PurchasingOrdersManage)
            .WithIfMatch();

        orders.MapPut("/{id:guid}/lines", async (Guid id, ReplacePurchaseLinesRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new ReplacePurchaseLinesCommand(id, version.Value, [.. (body.Lines ?? []).Select(line => new PurchaseLineInput(line.VariantId, line.QuantityOrdered, line.UnitCost))]),
                    ct)).ToHttpResult())
            .WithSummary("Replaces the lines of a DRAFT order (1 to 500, each variant once) and recomputes the subtotal; requires If-Match")
            .WithErrorCodes(ErrorCodes.PoNotEditable, ErrorCodes.NotTracked, ErrorCodes.InvalidQuantity)
            .RequirePermission(PermissionCodes.PurchasingOrdersManage)
            .WithIfMatch();

        orders.MapPost("/{id:guid}/approve", async (Guid id, OptionalExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ApprovePurchaseOrderCommand(id, version.Value), ct)).ToHttpResult())
            .WithSummary("Approves a DRAFT order (audited; publishes purchase_order.approved). If-Match is optional")
            .WithErrorCodes(ErrorCodes.PoNotEditable, ErrorCodes.SupplierInactive, ErrorCodes.BranchInactive)
            .RequirePermission(PermissionCodes.PurchasingOrdersApprove);

        orders.MapPost("/{id:guid}/cancel", async (Guid id, OptionalExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CancelPurchaseOrderCommand(id, version.Value), ct)).ToHttpResult())
            .WithSummary("Cancels a DRAFT or APPROVED order that received nothing. If-Match is optional")
            .WithErrorCodes(ErrorCodes.PoNotEditable)
            .RequirePermission(PermissionCodes.PurchasingOrdersManage);

        orders.MapPost("/{id:guid}/close", async (Guid id, OptionalExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ClosePurchaseOrderCommand(id, version.Value), ct)).ToHttpResult())
            .WithSummary("Closes by hand what is still pending of an APPROVED or PARTIALLY_RECEIVED order (publishes purchase_order.closed). If-Match is optional")
            .WithErrorCodes(ErrorCodes.PoNotEditable)
            .RequirePermission(PermissionCodes.PurchasingOrdersManage);
    }
}
