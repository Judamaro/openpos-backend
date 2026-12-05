// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Endpoints;

/// <summary>Minimal API endpoints of the Customers module (<c>/customers</c>).</summary>
internal static class CustomerEndpoints
{
    /// <summary>Maps the customer endpoints.</summary>
    /// <param name="endpoints">The route builder.</param>
    public static void MapCustomerEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/customers").WithTags("Customers");

        group.MapGet("/", async (
                    [FromQuery(Name = "q")] string? q,
                    [FromQuery(Name = "with_balance")] bool? withBalance,
                    [FromQuery(Name = "cursor")] string? cursor,
                    [FromQuery(Name = "limit")] int? limit,
                    IDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                (await dispatcher.Query(new ListCustomersQuery(q, withBalance ?? false, cursor, limit), cancellationToken)).ToHttpResult(page => Results.Ok(new { data = page.Data, next_cursor = page.NextCursor })))
            .WithSummary("Lists active customers by name with their credit data (credit_enabled, credit_limit, balance); with_balance=true keeps only those that owe (balance > 0); q filters like search; cursor pagination")
            .RequirePermission(PermissionCodes.CustomersRead);

        group.MapPut("/{id:guid}/credit", async (Guid id, SetCreditRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Send(new SetCustomerCreditCommand(id, version.Value, body.Enabled, body.Limit), cancellationToken)).ToHttpResult())
            .WithSummary("Enables or disables credit and sets the limit (audited); requires If-Match. CREDIT_NOT_ALLOWED for Consumidor final and anonymized customers")
            .RequirePermission(PermissionCodes.CustomersCreditManage)
            .WithIfMatch();

        group.MapPost("/{id:guid}/credit/adjustments", async (Guid id, AdjustCreditRequest body, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Send(new AdjustCustomerCreditCommand(id, body.Amount, body.Reason), cancellationToken)).ToCreatedResult(_ => $"/api/v1/customers/{id}/credit"))
            .WithSummary("Corrects the balance with a positive (owes more) or negative (owes less) amount and a mandatory reason (audited)")
            .RequirePermission(PermissionCodes.CustomersCreditManage);

        group.MapPost("/{id:guid}/credit/payments", async (Guid id, CreditPaymentRequest body, IdempotencyKey key, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Send(new RecordCreditPaymentCommand(id, body.MethodId, body.Amount, body.Reference, body.Note, key.Value), cancellationToken)).ToCreatedResult(movement => $"/api/v1/customers/{id}/credit/payments/{movement.Entry.Id}/receipt"))
            .WithSummary("Records a payment (abono) on the account in the open cash session of the caller; cash payments add to the expected cash. CREDIT_OVERPAYMENT when above the balance; requires Idempotency-Key")
            .RequirePermission(PermissionCodes.CustomersCreditPayment)
            .WithIdempotencyKey();

        group.MapGet("/{id:guid}/credit", async (Guid id, [FromQuery(Name = "cursor")] string? cursor, [FromQuery(Name = "limit")] int? limit, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Query(new GetCustomerCreditQuery(id, cursor, limit), cancellationToken)).ToHttpResult())
            .WithSummary("The credit account: enabled, limit, balance, available and the ledger entries, newest first (cursor pagination)")
            .RequirePermission(PermissionCodes.CustomersRead);

        group.MapGet("/{id:guid}/credit/payments/{paymentId:guid}/receipt", async (Guid id, Guid paymentId, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Query(new GetCreditPaymentReceiptQuery(id, paymentId), cancellationToken)).ToHttpResult())
            .WithSummary("The printable proof of a credit payment: business, customer, method, amount, balance before and after")
            .RequirePermission(PermissionCodes.CustomersRead);

        group.MapGet("/{id:guid}/loyalty", async (Guid id, [FromQuery(Name = "cursor")] string? cursor, [FromQuery(Name = "limit")] int? limit, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Query(new GetCustomerLoyaltyQuery(id, cursor, limit), cancellationToken)).ToHttpResult())
            .WithSummary("The loyalty account: points balance (negative after the void of a sale whose points were spent), the value of a point and the ledger entries, newest first (cursor pagination)")
            .RequirePermission(PermissionCodes.CustomersRead);

        group.MapPost("/{id:guid}/loyalty/adjustments", async (Guid id, AdjustLoyaltyRequest body, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Send(new AdjustCustomerLoyaltyCommand(id, body.Points, body.Reason), cancellationToken)).ToCreatedResult(_ => $"/api/v1/customers/{id}/loyalty"))
            .WithSummary("Corrects the points of the customer with a positive or negative whole number and a mandatory reason (audited)")
            .RequirePermission(PermissionCodes.CustomersCreditManage);

        group.MapGet("/search", async ([FromQuery(Name = "q")] string? q, [FromQuery(Name = "limit")] int? limit, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Query(new SearchCustomersQuery(q, limit), cancellationToken)).ToHttpResult(list => Results.Ok(new { data = list, next_cursor = (string?)null })))
            .WithSummary("Searches by name, document, phone or e-mail (accent- and case-insensitive; a phone may be typed with spaces or dashes)")
            .RequirePermission(PermissionCodes.CustomersRead);

        group.MapPost("/", async (CreateCustomerRequest body, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Send(
                    new CreateCustomerCommand(
                        body.Id,
                        body.Type ?? CustomerType.Person,
                        body.FullName,
                        body.DocumentType,
                        body.DocumentNumber,
                        body.Phone,
                        body.Email,
                        body.Address,
                        body.City,
                        body.TaxRegime,
                        body.MarketingOptIn ?? false,
                        body.PrivacyPolicyVersion,
                        body.Notes,
                        body.FiscalData),
                    cancellationToken)).ToCreatedResult(customer => $"/api/v1/customers/{customer.Id}"))
            .WithSummary("Creates a customer; only the name is mandatory. CUSTOMER_DUPLICATE (with existing_id) when the document, phone or e-mail is taken, INVALID_DOCUMENT")
            .RequirePermission(PermissionCodes.CustomersCreate);

        group.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Query(new GetCustomerQuery(id), cancellationToken)).ToHttpResult())
            .WithSummary("A customer")
            .RequirePermission(PermissionCodes.CustomersRead);

        group.MapGet("/{id:guid}/sales", async (
                    Guid id,
                    [FromQuery(Name = "cursor")] string? cursor,
                    [FromQuery(Name = "from")] DateTimeOffset? from,
                    [FromQuery(Name = "to")] DateTimeOffset? to,
                    [FromQuery(Name = "limit")] int? limit,
                    [FromQuery(Name = "sort")] string? sort,
                    IDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                (await dispatcher.Query(new ListCustomerSalesQuery(id, from, to, cursor, limit, sort), cancellationToken)).ToHttpResult(page => Results.Ok(new { data = page.Data, next_cursor = page.NextCursor })))
            .WithSummary("Purchase history of the customer, newest first (COMPLETED and VOIDED marked). The lines need customers.history.read")
            .WithSort(CustomerSalesSort.Description)
            .RequirePermission(PermissionCodes.CustomersRead);

        group.MapGet("/{id:guid}/stats", async (Guid id, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Query(new GetCustomerStatsQuery(id), cancellationToken)).ToHttpResult())
            .WithSummary("Purchases, total spent (voided sales excluded), average ticket, last purchase and top 5 products")
            .RequirePermission(PermissionCodes.CustomersRead);

        group.MapPatch("/{id:guid}", async (Guid id, UpdateCustomerRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Send(
                    new UpdateCustomerCommand(
                        id,
                        version.Value,
                        body.FullName,
                        body.Type,
                        body.DocumentType,
                        body.DocumentNumber,
                        body.Phone,
                        body.Email,
                        body.Address,
                        body.City,
                        body.TaxRegime,
                        body.MarketingOptIn,
                        body.PrivacyPolicyVersion,
                        body.Notes,
                        body.FiscalData),
                    cancellationToken)).ToHttpResult())
            .WithSummary("Updates a customer (a field sent as null is cleared); requires If-Match. SYSTEM_CUSTOMER_IMMUTABLE for Consumidor final")
            .RequirePermission(PermissionCodes.CustomersUpdate)
            .WithIfMatch();

        group.MapPost("/{id:guid}/anonymize", async (Guid id, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Send(new AnonymizeCustomerCommand(id), cancellationToken)).ToHttpResult())
            .WithSummary("Erases the personal data of the customer; the id and the sales that point at it remain")
            .RequirePermission(PermissionCodes.CustomersDelete);

        group.MapGet("/{id:guid}/export", async (Guid id, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Query(new ExportCustomerQuery(id), cancellationToken)).ToHttpResult())
            .WithSummary("The data held about the customer, as JSON (habeas data)")
            .RequirePermission(PermissionCodes.CustomersRead);

        endpoints.MapGet("/settings/loyalty", async (IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Query(new GetLoyaltySettingsQuery(), cancellationToken)).ToHttpResult())
            .WithTags("Customers")
            .WithSummary("The loyalty program: enabled (default false), amount_per_point (total paid per point earned), point_value (what a point is worth) and min_points_to_redeem")
            .RequirePermission(PermissionCodes.MarketingCouponsManage);

        endpoints.MapPatch("/settings/loyalty", async (LoyaltySettingsRequest body, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Send(new UpdateLoyaltySettingsCommand(body.Enabled, body.AmountPerPoint, body.PointValue, body.MinPointsToRedeem), cancellationToken)).ToHttpResult())
            .WithTags("Customers")
            .WithSummary("Updates the loyalty program (audited); what is not sent stays")
            .RequirePermission(PermissionCodes.MarketingCouponsManage);
    }
}
