// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Endpoints;

/// <summary>Minimal API endpoints of the payment phase: complete, void, receipt, reprint, print status and search.</summary>
internal static class SalesPaymentEndpoints
{
    public static void MapSalesPaymentEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var sales = endpoints.MapGroup("/sales").WithTags("Sales");

        sales.MapGet("/", async (
                [FromQuery(Name = "ticket_number")] string? ticketNumber,
                DateTimeOffset? from,
                DateTimeOffset? to,
                decimal? total,
                [FromQuery(Name = "customer_id")] Guid? customerId,
                [FromQuery(Name = "reference_last4")] string? referenceLast4,
                string? status,
                [FromQuery(Name = "branch_id")] Guid? branchId,
                [FromQuery(Name = "register_id")] Guid? registerId,
                int? limit,
                string? cursor,
                string? sort,
                IDispatcher dispatcher,
                CancellationToken ct) =>
                ParseStatus(status, out var saleStatus)
                    ? (await dispatcher.Query(
                        new SearchSalesQuery(new SaleSearchCriteria(ticketNumber, from, to, total, customerId, referenceLast4, saleStatus, branchId, null, limit, cursor, sort, registerId)),
                        ct)).ToHttpResult(page => Results.Ok(new { data = page.Data, next_cursor = page.NextCursor }))
                    : Error.Validation("status", "is not a sale status", "invalid").ToProblem())
            .WithSummary("Searches sales by ticket_number, from/to, total, customer_id, reference_last4 (last 4 of a payment reference), register_id and status; cursor pagination, sort (see the parameter), branch scope. status=PARKED lists the parked sales (parked_label, parked_at, total), newest parked first, sortable by parked_at or total, whoever parked them")
            .WithSort(SalesQueries.Sort.Description)
            .RequirePermission(PermissionCodes.SalesCreate);

        sales.MapPost("/{id:guid}/complete", async (Guid id, CompleteSaleRequest body, ExpectedVersion version, IdempotencyKey key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CompleteSaleCommand(id, version.Value, body.Payments ?? [], body.Print ?? false, body.Note, key.Value), ct)).ToHttpResult())
            .WithSummary("Completes the sale in one transaction: payments, change, cash rounding, stock, ticket number, cash ledger. Requires If-Match and Idempotency-Key")
            .RequirePermission(PermissionCodes.SalesCreate)
            .WithIfMatch()
            .WithIdempotencyKey();

        sales.MapPost("/{id:guid}/layaway", async (Guid id, LayawayRequest body, ExpectedVersion version, IdempotencyKey key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new StartLayawayCommand(id, version.Value, body.Payments ?? [], body.ExpiresAt, key.Value), ct)).ToHttpResult())
            .WithSummary("Starts a layaway (separado): DRAFT to PARTIALLY_PAID with a deposit of at least layaway_min_deposit_percent of the total (DEPOSIT_TOO_LOW) and less than the total (use complete). Needs a customer other than Consumidor final (CUSTOMER_REQUIRED); no STORE_CREDIT (METHOD_NOT_ALLOWED). Freezes prices, reserves the stock (INSUFFICIENT_STOCK), no ticket number yet. expires_at defaults to today plus layaway_days. Requires If-Match and Idempotency-Key")
            .RequirePermission(PermissionCodes.SalesCreate)
            .WithIfMatch()
            .WithIdempotencyKey();

        sales.MapPost("/{id:guid}/payments", async (Guid id, LayawayPaymentsRequest body, ExpectedVersion version, IdempotencyKey key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new AddLayawayPaymentsCommand(id, version.Value, body.Payments ?? [], key.Value), ct)).ToHttpResult())
            .WithSummary("Receives payments on a layaway in the open cash session of the caller's register (any register of the branch). When they reach the pending amount the sale is COMPLETED in the same transaction: reservation released, stock out, ticket number of this register, sale.completed. SALE_NOT_PARTIALLY_PAID otherwise. Requires If-Match and Idempotency-Key")
            .RequirePermission(PermissionCodes.SalesCreate)
            .WithIfMatch()
            .WithIdempotencyKey();

        sales.MapPost("/{id:guid}/cancel-layaway", async (Guid id, CancelLayawayRequest body, ExpectedVersion version, IdempotencyKey key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CancelLayawayCommand(id, version.Value, body.Reason, body.RefundMethodId, key.Value), ct)).ToHttpResult())
            .WithSummary("Cancels a layaway (PARTIALLY_PAID to CANCELLED, audited): releases the reservation and returns what was paid, in cash out of the open session or, with a STORE_CREDIT refund_method_id, as a negative adjustment of the customer credit. Requires If-Match and Idempotency-Key")
            .RequirePermission(PermissionCodes.SalesLayawayCancel)
            .WithIfMatch()
            .WithIdempotencyKey();

        endpoints.MapGet("/settings/sales", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetSalesSettingsQuery(), ct)).ToHttpResult())
            .WithTags("Sales")
            .WithSummary("The sales settings: layaway_min_deposit_percent (default 20) and layaway_days (default 30). Readable with sales.create (the POS shows the minimum deposit before a layaway) or settings.payments.manage")
            .RequireAnyPermission(PermissionCodes.SettingsPaymentsManage, PermissionCodes.SalesCreate);

        endpoints.MapPatch("/settings/sales", async (SalesSettingsRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UpdateSalesSettingsCommand(body.LayawayMinDepositPercent, body.LayawayDays), ct)).ToHttpResult())
            .WithTags("Sales")
            .WithSummary("Updates the layaway rules (audited): layaway_min_deposit_percent 0 to 100, layaway_days 1 to 365; what is not sent stays")
            .RequirePermission(PermissionCodes.SettingsPaymentsManage);

        sales.MapPost("/{id:guid}/void", async (Guid id, VoidSaleRequest body, IdempotencyKey key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new VoidSaleCommand(id, body.ReasonCode, body.Note, key.Value), ct)).ToHttpResult())
            .WithSummary("Voids a COMPLETED sale (sales.void or X-Override-Token; max_void_amount; sales.void.closed_session for a closed session)")
            .RequirePermission(PermissionCodes.SalesCreate)
            .RequiresHandlerPermission(PermissionCodes.SalesVoid, PermissionCodes.SalesVoidClosedSession)
            .WithIdempotencyKey();

        sales.MapGet("/{id:guid}/receipt", async (Guid id, string? format, [FromQuery(Name = "printer_id")] Guid? printerId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetReceiptQuery(id, format, printerId), ct)).ToHttpResult(ToResult))
            .WithSummary("The neutral receipt as JSON (with the template), or format=escpos (bytes) / format=text for printer_id")
            .RequirePermission(PermissionCodes.SalesCreate);

        sales.MapPost("/{id:guid}/reprint", async (Guid id, string? format, [FromQuery(Name = "printer_id")] Guid? printerId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ReprintSaleCommand(id, format, printerId), ct)).ToHttpResult(ToResult))
            .WithSummary("The receipt as a copy (is_copy, reprint_number, ANULADA when voided); the last sale of the open session is free, otherwise sales.receipt.reprint")
            .RequirePermission(PermissionCodes.SalesCreate)
            .RequiresHandlerPermission(PermissionCodes.SalesReceiptReprint);

        sales.MapPost("/{id:guid}/print-status", async (Guid id, PrintStatusRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ReportPrintStatusCommand(id, body.Status, body.Error, body.PrinterId), ct)).ToHttpResult())
            .WithSummary("The client reports PRINTED or FAILED; the sale itself never changes")
            .RequirePermission(PermissionCodes.SalesCreate);

        endpoints.MapGet("/void-reasons", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListVoidReasonsQuery(true), ct)).ToHttpResult(list => Results.Ok(new { data = list, next_cursor = (string?)null })))
            .WithTags("Sales")
            .WithSummary("The active void reasons (POS-06)")
            .RequireAuthenticatedUser();
    }

    private static bool ParseStatus(string? text, out SaleStatus? status)
    {
        status = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (Enum.TryParse<SaleStatus>(text.Replace("_", string.Empty, StringComparison.Ordinal), true, out var parsed))
        {
            status = parsed;
            return true;
        }

        return false;
    }

    private static IResult ToResult(ReceiptOutput output) =>
        output.Document is { } document ? Results.Ok(document) : Results.File(output.Content!, output.ContentType);
}
