// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Endpoints;

/// <summary>Request body: create sale.</summary>
/// <param name="Id">The id.</param>
/// <param name="CustomerId">The customer identifier.</param>
/// <param name="OfflineOrigin">The offline origin.</param>
/// <param name="ClientCreatedAt">The client created at.</param>
public sealed record CreateSaleRequest(Guid? Id, Guid? CustomerId, bool? OfflineOrigin, DateTimeOffset? ClientCreatedAt);

/// <summary>Request body: park sale.</summary>
/// <param name="Label">The optional label (at most 40 characters).</param>
public sealed record ParkSaleRequest(string? Label);

/// <summary>Request body: one portion of a line in a part of a split.</summary>
/// <param name="LineId">The line of the sale.</param>
/// <param name="Quantity">The quantity assigned to the part.</param>
public sealed record SplitLineRequest(Guid? LineId, [property: QuantityString] decimal? Quantity);

/// <summary>Request body: one part of a split.</summary>
/// <param name="Lines">The portions.</param>
public sealed record SplitPartRequest(IReadOnlyList<SplitLineRequest>? Lines);

/// <summary>Request body: split sale.</summary>
/// <param name="Parts">The 2 to 10 parts.</param>
public sealed record SplitSaleRequest(IReadOnlyList<SplitPartRequest>? Parts);

/// <summary>Request body: add line.</summary>
/// <param name="VariantId">The variant identifier.</param>
/// <param name="Code">The code.</param>
/// <param name="Quantity">The quantity.</param>
/// <param name="UnitPrice">The unit price.</param>
/// <param name="Modifiers">The ids of the modifier options picked for the line (CAT-05); each becomes a sub-line that follows the quantity of the line.</param>
public sealed record AddLineRequest(Guid? VariantId, string? Code, [property: QuantityString] decimal? Quantity, [property: MoneyString] decimal? UnitPrice, IReadOnlyList<Guid>? Modifiers);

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
/// <param name="Modifiers">The ids of the modifier options picked for the line (CAT-05); only with a variant.</param>
public sealed record PreviewLineRequest(
    Guid? VariantId,
    [property: MoneyString] decimal? UnitPrice,
    [property: QuantityString] decimal? Quantity,
    IReadOnlyList<PreviewTaxRequest>? Taxes,
    bool? NoDiscount,
    PreviewDiscountRequest? Discount,
    IReadOnlyList<Guid>? Modifiers = null);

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
        endpoints.MapMarketingEndpoints();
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

        sales.MapPost("/{id:guid}/park", async (Guid id, ParkSaleRequest? body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ParkSaleCommand(id, version.Value, body?.Label), ct)).ToHttpResult())
            .WithSummary("DRAFT to PARKED with an optional label (at most 40 characters); needs at least one line (EMPTY_SALE) and at most 20 parked sales per register (PARKED_LIMIT_EXCEEDED); a parked sale cannot be edited; requires If-Match")
            .WithErrorCodes(ErrorCodes.EmptySale, ErrorCodes.ParkedLimitExceeded, ErrorCodes.SaleNotEditable)
            .RequirePermission(PermissionCodes.SalesCreate)
            .WithIfMatch();

        sales.MapPost("/{id:guid}/resume", async (Guid id, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ResumeSaleCommand(id, version.Value), ct)).ToHttpResult())
            .WithSummary("PARKED to DRAFT from a terminal of the same register (SALE_REGISTER_MISMATCH) while its cash session is open (CASH_SESSION_CLOSED); the resuming cashier becomes the cashier of the sale; prices are not recalculated; requires If-Match")
            .WithErrorCodes(ErrorCodes.SaleRegisterMismatch, ErrorCodes.CashSessionClosed, ErrorCodes.SaleNotEditable)
            .RequirePermission(PermissionCodes.SalesCreate)
            .WithIfMatch();

        sales.MapPost("/{id:guid}/split", async (Guid id, SplitSaleRequest body, ExpectedVersion version, IdempotencyKey key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new SplitSaleCommand(
                        id,
                        version.Value,
                        [.. (body.Parts ?? []).Select(part => new SplitPartInput([.. (part.Lines ?? []).Select(line => new SplitLineInput(line.LineId ?? Guid.Empty, line.Quantity ?? 0m))]))],
                        key.Value),
                    ct)).ToHttpResult(children => Results.Created($"/api/v1/sales/{id}", new { data = children })))
            .WithSummary("Splits a DRAFT into 2 to 10 child DRAFT sales (same register, terminal, session, customer and note) that are charged separately; every quantity of every line must be assigned exactly (SPLIT_INCOMPLETE lists the lines, INVALID_QUANTITY); line and document discounts are carried over (AMOUNT prorated, residue to the largest); the original becomes SPLIT; requires If-Match and Idempotency-Key")
            .WithErrorCodes(ErrorCodes.SplitIncomplete, ErrorCodes.InvalidQuantity, ErrorCodes.SaleNotEditable, ErrorCodes.CashSessionClosed)
            .RequirePermission(PermissionCodes.SalesCreate)
            .WithIfMatch()
            .WithIdempotencyKey();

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
                (await dispatcher.Send(new AddSaleLineCommand(id, version.Value, body.VariantId, body.Code, body.Quantity, body.UnitPrice, body.Modifiers), ct)).ToHttpResult())
            .WithSummary("Adds a variant (variant_id) or a scanned code to a DRAFT; the same variant at the same price and with the same modifiers adds to the existing line. modifiers (option ids of the groups of the product) become sub-lines that follow the line (MODIFIERS_INVALID). unit_price overrides the price (sales.price.override). Requires If-Match")
            .RequirePermission(PermissionCodes.SalesCreate)
            .RequiresHandlerPermission(PermissionCodes.SalesPriceOverride)
            .WithIfMatch();

        lines.MapPatch("/{lineId:guid}", async (Guid id, Guid lineId, UpdateLineRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UpdateSaleLineCommand(id, lineId, version.Value, body.Quantity, body.UnitPrice, body.Note), ct)).ToHttpResult())
            .WithSummary("Changes quantity (0 removes the line and its modifier sub-lines), unit price (sales.price.override, X-Override-Token allowed) or note; a modifier sub-line cannot be changed (LINE_IS_MODIFIER); requires If-Match")
            .RequirePermission(PermissionCodes.SalesCreate)
            .RequiresHandlerPermission(PermissionCodes.SalesPriceOverride)
            .WithIfMatch();

        lines.MapDelete("/{lineId:guid}", async (Guid id, Guid lineId, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new RemoveSaleLineCommand(id, lineId, version.Value), ct)).ToHttpResult())
            .WithSummary("Removes a line with its modifier sub-lines (LINE_IS_MODIFIER on a sub-line); after the pre-bill was printed it needs sales.line.remove_after_print; requires If-Match")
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
            .WithSummary("Sets the discount of a line (PERCENT 0-100 or AMOUNT; LINE_IS_MODIFIER on a modifier sub-line, which takes no line discount). Above the role limit: DISCOUNT_LIMIT_EXCEEDED unless sales.discount.apply_above_limit or X-Override-Token; DISCOUNT_REASON_REQUIRED, DISCOUNT_EXCEEDS_AMOUNT, PRODUCT_NOT_DISCOUNTABLE; requires If-Match")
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
                            line.Discount is { Type: { } kind, Value: { } value } ? new PreviewDiscountInput(kind, value) : null,
                            line.Modifiers))],
                        body.DocumentDiscount is { Type: { } documentKind, Value: { } documentValue } ? new PreviewDiscountInput(documentKind, documentValue) : null,
                        body.PricesIncludeTax),
                    ct)).ToHttpResult())
            .WithTags("Pricing")
            .WithSummary("Runs the totals engine over the lines without persisting anything: variants (price and taxes from the catalog) or explicit price and taxes; modifiers of a variant line are priced as sub-lines listed after it")
            .RequirePermission(PermissionCodes.PosCatalogRead);

    private static Error? Validate(DiscountRequest body) =>
        body.Type is null ? SaleErrors.Required("type", "is required (PERCENT or AMOUNT)")
        : body.Value is null ? SaleErrors.Required("value")
        : null;
}
