// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Endpoints;

/// <summary>Request body: create sale.</summary>
/// <param name="Id">The id.</param>
/// <param name="CustomerId">The customer identifier.</param>
/// <param name="OfflineOrigin">The offline origin.</param>
/// <param name="ClientCreatedAt">The client created at.</param>
public sealed record CreateSaleRequest(Guid? Id, Guid? CustomerId, bool? OfflineOrigin, DateTimeOffset? ClientCreatedAt);

/// <summary>Request body: add line.</summary>
/// <param name="VariantId">The variant identifier.</param>
/// <param name="Code">The code.</param>
/// <param name="Quantity">The quantity.</param>
/// <param name="UnitPrice">The unit price.</param>
public sealed record AddLineRequest(Guid? VariantId, string? Code, [property: QuantityString] decimal? Quantity, [property: MoneyString] decimal? UnitPrice);

/// <summary>Request body: update line.</summary>
/// <param name="Quantity">The quantity.</param>
/// <param name="UnitPrice">The unit price.</param>
/// <param name="Note">The note.</param>
public sealed record UpdateLineRequest([property: QuantityString] decimal? Quantity, [property: MoneyString] decimal? UnitPrice, Patchable<string?> Note);

/// <summary>Request body: set customer.</summary>
/// <param name="CustomerId">The customer identifier.</param>
public sealed record SetCustomerRequest(Guid? CustomerId);

/// <summary>Request body: discount.</summary>
/// <param name="Type">The type.</param>
/// <param name="Value">The value.</param>
/// <param name="ReasonCode">The reason code.</param>
public sealed record DiscountRequest(DiscountKind? Type, [property: MoneyString] decimal? Value, string? ReasonCode);

/// <summary>Request body: preview tax.</summary>
/// <param name="Name">The name.</param>
/// <param name="Type">The type.</param>
/// <param name="Rate">The rate.</param>
/// <param name="IsCompound">Whether it is compound.</param>
/// <param name="FiscalCode">The fiscal code.</param>
public sealed record PreviewTaxRequest(string? Name, TaxRateType? Type, [property: RateString] decimal Rate, bool? IsCompound, string? FiscalCode);

/// <summary>Request body: preview discount.</summary>
/// <param name="Type">The type.</param>
/// <param name="Value">The value.</param>
public sealed record PreviewDiscountRequest(DiscountKind? Type, [property: MoneyString] decimal? Value);

/// <summary>Request body: preview line.</summary>
/// <param name="VariantId">The variant identifier.</param>
/// <param name="UnitPrice">The unit price.</param>
/// <param name="Quantity">The quantity.</param>
/// <param name="Taxes">The taxes.</param>
/// <param name="NoDiscount">The no discount.</param>
/// <param name="Discount">The discount.</param>
public sealed record PreviewLineRequest(
    Guid? VariantId,
    [property: MoneyString] decimal? UnitPrice,
    [property: QuantityString] decimal? Quantity,
    IReadOnlyList<PreviewTaxRequest>? Taxes,
    bool? NoDiscount,
    PreviewDiscountRequest? Discount);

/// <summary>Request body: pricing preview.</summary>
/// <param name="Lines">The lines.</param>
/// <param name="DocumentDiscount">The document discount.</param>
/// <param name="PricesIncludeTax">The prices include tax.</param>
public sealed record PricingPreviewRequest(IReadOnlyList<PreviewLineRequest>? Lines, PreviewDiscountRequest? DocumentDiscount, bool? PricesIncludeTax);

/// <summary>Minimal API endpoints: sales.</summary>
internal static class SalesEndpoints
{
    public static void MapSalesEndpoints(this IEndpointRouteBuilder endpoints)
    {
        MapSales(endpoints);
        MapLines(endpoints);
        MapDiscounts(endpoints);
        MapPricing(endpoints);
        endpoints.MapSalesPaymentEndpoints();
        endpoints.MapPrintingEndpoints();
    }

    private static void MapSales(IEndpointRouteBuilder endpoints)
    {
        var sales = endpoints.MapGroup("/sales").WithTags("Sales");

        sales.MapPost("/", async (CreateSaleRequest? body, IdempotencyKey key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CreateSaleCommand(body?.Id, body?.CustomerId, body?.OfflineOrigin ?? false, body?.ClientCreatedAt, key.Value), ct))
                    .ToCreatedResult(sale => $"/api/v1/sales/{sale.Id}"))
            .WithSummary("Creates a DRAFT sale in the open cash session of the terminal's register (NO_OPEN_CASH_SESSION, CASH_SESSION_CLOSED); the client may send its own UUIDv7 id")
            .RequirePermission(PermissionCodes.SalesCreate)
            .WithIdempotencyKey();

        sales.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetSaleQuery(id), ct)).ToHttpResult())
            .WithSummary("The sale with its lines, taxes and totals; the ETag is its version")
            .RequirePermission(PermissionCodes.SalesCreate);

        sales.MapPost("/{id:guid}/customer", async (Guid id, SetCustomerRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                body.CustomerId is not { } customerId
                    ? SaleErrors.Required("customer_id").ToProblem()
                    : (await dispatcher.Send(new SetSaleCustomerCommand(id, version.Value, customerId), ct)).ToHttpResult())
            .WithSummary("Assigns the customer of a DRAFT sale; requires If-Match")
            .RequirePermission(PermissionCodes.SalesCreate)
            .WithIfMatch();

        sales.MapPost("/{id:guid}/discard", async (Guid id, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DiscardSaleCommand(id, version.Value), ct)).ToHttpResult())
            .WithSummary("DRAFT to DISCARDED (event sale.discarded); requires If-Match")
            .RequirePermission(PermissionCodes.SalesCreate)
            .WithIfMatch();

        endpoints.MapGet("/discount-reasons", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListDiscountReasonsQuery(true), ct)).ToHttpResult(list => Results.Ok(new { data = list, next_cursor = (string?)null })))
            .WithTags("Sales")
            .WithSummary("The active discount reasons (POS-03 RN-5)")
            .RequirePermission(PermissionCodes.SalesDiscountApply);
    }

    private static void MapLines(IEndpointRouteBuilder endpoints)
    {
        var lines = endpoints.MapGroup("/sales/{id:guid}/lines").WithTags("Sales");

        lines.MapPost("/", async (Guid id, AddLineRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new AddSaleLineCommand(id, version.Value, body.VariantId, body.Code, body.Quantity, body.UnitPrice), ct)).ToHttpResult())
            .WithSummary("Adds a variant (variant_id) or a scanned code to a DRAFT; the same variant at the same price adds to the existing line. unit_price overrides the price (sales.price.override). Requires If-Match")
            .RequirePermission(PermissionCodes.SalesCreate)
            .RequiresHandlerPermission(PermissionCodes.SalesPriceOverride)
            .WithIfMatch();

        lines.MapPatch("/{lineId:guid}", async (Guid id, Guid lineId, UpdateLineRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UpdateSaleLineCommand(id, lineId, version.Value, body.Quantity, body.UnitPrice, body.Note), ct)).ToHttpResult())
            .WithSummary("Changes quantity (0 removes the line), unit price (sales.price.override, X-Override-Token allowed) or note; requires If-Match")
            .RequirePermission(PermissionCodes.SalesCreate)
            .RequiresHandlerPermission(PermissionCodes.SalesPriceOverride)
            .WithIfMatch();

        lines.MapDelete("/{lineId:guid}", async (Guid id, Guid lineId, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new RemoveSaleLineCommand(id, lineId, version.Value), ct)).ToHttpResult())
            .WithSummary("Removes a line; after the pre-bill was printed it needs sales.line.remove_after_print; requires If-Match")
            .RequirePermission(PermissionCodes.SalesCreate)
            .RequiresHandlerPermission(PermissionCodes.SalesLineRemoveAfterPrint)
            .WithIfMatch();
    }

    private static void MapDiscounts(IEndpointRouteBuilder endpoints)
    {
        var sales = endpoints.MapGroup("/sales/{id:guid}").WithTags("Sales");

        sales.MapPut("/lines/{lineId:guid}/discount", async (Guid id, Guid lineId, DiscountRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                Validate(body) is { } invalid
                    ? invalid.ToProblem()
                    : (await dispatcher.Send(new SetLineDiscountCommand(id, lineId, version.Value, body.Type!.Value, body.Value!.Value, body.ReasonCode), ct)).ToHttpResult())
            .WithSummary("Sets the discount of a line (PERCENT 0-100 or AMOUNT). Above the role limit: DISCOUNT_LIMIT_EXCEEDED unless sales.discount.apply_above_limit or X-Override-Token; DISCOUNT_REASON_REQUIRED, DISCOUNT_EXCEEDS_AMOUNT, PRODUCT_NOT_DISCOUNTABLE; requires If-Match")
            .RequirePermission(PermissionCodes.SalesDiscountApply)
            .RequiresHandlerPermission(PermissionCodes.SalesDiscountApplyAboveLimit)
            .WithIfMatch();

        sales.MapDelete("/lines/{lineId:guid}/discount", async (Guid id, Guid lineId, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ClearLineDiscountCommand(id, lineId, version.Value), ct)).ToHttpResult())
            .WithSummary("Removes the discount of a line; requires If-Match")
            .RequirePermission(PermissionCodes.SalesDiscountApply)
            .WithIfMatch();

        sales.MapPut("/discount", async (Guid id, DiscountRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                Validate(body) is { } invalid
                    ? invalid.ToProblem()
                    : (await dispatcher.Send(new SetDocumentDiscountCommand(id, version.Value, body.Type!.Value, body.Value!.Value, body.ReasonCode), ct)).ToHttpResult())
            .WithSummary("Sets the document discount, prorated over the discountable lines with the rounding residue on the largest one; same errors as the line discount; requires If-Match")
            .RequirePermission(PermissionCodes.SalesDiscountApply)
            .RequiresHandlerPermission(PermissionCodes.SalesDiscountApplyAboveLimit)
            .WithIfMatch();

        sales.MapDelete("/discount", async (Guid id, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ClearDocumentDiscountCommand(id, version.Value), ct)).ToHttpResult())
            .WithSummary("Removes the document discount; requires If-Match")
            .RequirePermission(PermissionCodes.SalesDiscountApply)
            .WithIfMatch();
    }

    private static void MapPricing(IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("/pricing/preview", async (PricingPreviewRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(
                    new PricingPreviewQuery(
                        [.. (body.Lines ?? []).Select(line => new PreviewLineInput(
                            line.VariantId,
                            line.UnitPrice,
                            line.Quantity,
                            line.Taxes?.Select(tax => new PreviewTaxInput(tax.Name, tax.Type, tax.Rate, tax.IsCompound ?? false, tax.FiscalCode)).ToList(),
                            line.NoDiscount,
                            line.Discount is { Type: { } kind, Value: { } value } ? new PreviewDiscountInput(kind, value) : null))],
                        body.DocumentDiscount is { Type: { } documentKind, Value: { } documentValue } ? new PreviewDiscountInput(documentKind, documentValue) : null,
                        body.PricesIncludeTax),
                    ct)).ToHttpResult())
            .WithTags("Pricing")
            .WithSummary("Runs the totals engine over the lines without persisting anything: variants (price and taxes from the catalog) or explicit price and taxes")
            .RequirePermission(PermissionCodes.PosCatalogRead);

    private static Error? Validate(DiscountRequest body) =>
        body.Type is null ? SaleErrors.Required("type", "is required (PERCENT or AMOUNT)")
        : body.Value is null ? SaleErrors.Required("value")
        : null;
}
