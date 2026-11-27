// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Modules.Customers.Application.Customers;
using OpenPos.Modules.Customers.Domain;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;
using OpenPos.Web.Http;
using OpenPos.Web.Security;

namespace OpenPos.Modules.Customers.Infrastructure.Endpoints;

/// <summary>POST body. Only <c>full_name</c> is mandatory. <c>phone</c> is normalized to E.164 (+57 by default), <c>email</c> to lower case.</summary>
public sealed record CreateCustomerRequest(
    Guid? Id,
    CustomerType? Type,
    string? FullName,
    string? DocumentType,
    string? DocumentNumber,
    string? Phone,
    string? Email,
    string? Address,
    string? City,
    string? TaxRegime,
    bool? MarketingOptIn,
    string? PrivacyPolicyVersion,
    string? Notes,
    JsonElement? FiscalData);

public sealed record UpdateCustomerRequest(
    string? FullName,
    CustomerType? Type,
    Patchable<string?> DocumentType,
    Patchable<string?> DocumentNumber,
    Patchable<string?> Phone,
    Patchable<string?> Email,
    Patchable<string?> Address,
    Patchable<string?> City,
    Patchable<string?> TaxRegime,
    bool? MarketingOptIn,
    Patchable<string?> PrivacyPolicyVersion,
    Patchable<string?> Notes,
    Patchable<JsonElement?> FiscalData);

internal static class CustomerEndpoints
{
    public static void MapCustomerEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/customers").WithTags("Customers");

        group.MapGet("/search", async ([FromQuery(Name = "q")] string? q, [FromQuery(Name = "limit")] int? limit, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new SearchCustomersQuery(q, limit), ct)).ToHttpResult(list => Results.Ok(new { data = list, next_cursor = (string?)null })))
            .WithSummary("Searches by name, document, phone or e-mail (accent- and case-insensitive; a phone may be typed with spaces or dashes)")
            .RequirePermission(PermissionCodes.CustomersRead);

        group.MapPost("/", async (CreateCustomerRequest body, IDispatcher dispatcher, CancellationToken ct) =>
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
                    ct)).ToCreatedResult(c => $"/api/v1/customers/{c.Id}"))
            .WithSummary("Creates a customer; only the name is mandatory. CUSTOMER_DUPLICATE (with existing_id) when the document, phone or e-mail is taken, INVALID_DOCUMENT")
            .RequirePermission(PermissionCodes.CustomersCreate);

        group.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetCustomerQuery(id), ct)).ToHttpResult())
            .WithSummary("A customer")
            .RequirePermission(PermissionCodes.CustomersRead);

        group.MapPatch("/{id:guid}", async (Guid id, UpdateCustomerRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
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
                    ct)).ToHttpResult())
            .WithSummary("Updates a customer (a field sent as null is cleared); requires If-Match. SYSTEM_CUSTOMER_IMMUTABLE for Consumidor final")
            .RequirePermission(PermissionCodes.CustomersUpdate)
            .WithIfMatch();

        group.MapPost("/{id:guid}/anonymize", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new AnonymizeCustomerCommand(id), ct)).ToHttpResult())
            .WithSummary("Erases the personal data of the customer; the id and the sales that point at it remain")
            .RequirePermission(PermissionCodes.CustomersDelete);

        group.MapGet("/{id:guid}/export", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ExportCustomerQuery(id), ct)).ToHttpResult())
            .WithSummary("The data held about the customer, as JSON (habeas data)")
            .RequirePermission(PermissionCodes.CustomersRead);
    }
}
