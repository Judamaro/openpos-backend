// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Infrastructure.Endpoints;

/// <summary>Minimal API routes of the suppliers and the variants they sell (COM-01).</summary>
internal static class SupplierEndpoints
{
    /// <summary>Maps the <c>/suppliers</c> routes.</summary>
    /// <param name="endpoints">The route builder.</param>
    public static void MapSupplierEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var suppliers = endpoints.MapGroup("/suppliers").WithTags("Suppliers");

        suppliers.MapPost("/", async (CreateSupplierRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CreateSupplierCommand(body.Name, body.TaxId, body.Code, body.Email, body.Phone, body.PaymentTermsDays, body.Notes), ct))
                    .ToCreatedResult(supplier => $"/api/v1/suppliers/{supplier.Id}"))
            .WithSummary("Creates a supplier; the tax id (ignoring spaces and dots) and the code are unique (SUPPLIER_DUPLICATE)")
            .WithErrorCodes(ErrorCodes.SupplierDuplicate)
            .RequirePermission(PermissionCodes.PurchasingSuppliersManage);

        suppliers.MapGet("/", async (
                    [FromQuery(Name = "q")] string? q,
                    [FromQuery(Name = "status")] string? status,
                    [FromQuery(Name = "limit")] int? limit,
                    [FromQuery(Name = "cursor")] string? cursor,
                    [FromQuery(Name = "sort")] string? sort,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new ListSuppliersQuery(q, status, limit, cursor, sort), ct)).ToHttpResult())
            .WithSummary("Suppliers by name; q searches the name, tax id and code; status=ACTIVE|INACTIVE")
            .WithSort(SupplierQueries.SupplierSort.Description)
            .RequirePermission(PermissionCodes.PurchasingSuppliersRead);

        suppliers.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetSupplierQuery(id), ct)).ToHttpResult())
            .WithSummary("A supplier")
            .RequirePermission(PermissionCodes.PurchasingSuppliersRead);

        suppliers.MapPatch("/{id:guid}", async (Guid id, UpdateSupplierRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new UpdateSupplierCommand(id, version.Value, new SupplierPatch(body.Name, body.TaxId, body.Code, body.Email, body.Phone, body.PaymentTermsDays, body.Notes, body.Status)),
                    ct)).ToHttpResult())
            .WithSummary("Updates a supplier (a field that is not sent stays, an empty optional text clears it); status=INACTIVE deactivates it; requires If-Match")
            .WithErrorCodes(ErrorCodes.SupplierDuplicate)
            .RequirePermission(PermissionCodes.PurchasingSuppliersManage)
            .WithIfMatch();

        suppliers.MapDelete("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DeleteSupplierCommand(id), ct)).ToHttpResult())
            .WithSummary("Deletes a supplier that has no purchase orders or receipts (SUPPLIER_IN_USE otherwise; deactivate it instead)")
            .WithErrorCodes(ErrorCodes.SupplierInUse)
            .RequirePermission(PermissionCodes.PurchasingSuppliersManage);

        suppliers.MapGet("/{id:guid}/products", async (
                    Guid id,
                    [FromQuery(Name = "limit")] int? limit,
                    [FromQuery(Name = "cursor")] string? cursor,
                    [FromQuery(Name = "sort")] string? sort,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new ListSupplierProductsQuery(id, limit, cursor, sort), ct)).ToHttpResult())
            .WithSummary("The variants the supplier sells, with its SKU, last cost and whether it is the preferred supplier")
            .WithSort(SupplierQueries.ProductSort.Description)
            .RequirePermission(PermissionCodes.PurchasingSuppliersRead);

        suppliers.MapPut("/{id:guid}/products", async (Guid id, UpsertSupplierProductsRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new UpsertSupplierProductsCommand(id, [.. (body.Items ?? []).Select(item => new SupplierProductInput(item.VariantId, item.SupplierSku, item.IsPreferred))], body.Replace ?? false),
                    ct)).ToHttpResult(items => Results.Ok(new { data = items })))
            .WithSummary("Upserts the variants a supplier sells (up to 500; replace=true also removes the ones not listed); is_preferred=true makes it the only preferred supplier of the variant")
            .RequirePermission(PermissionCodes.PurchasingSuppliersManage);
    }
}
