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
    }
}
