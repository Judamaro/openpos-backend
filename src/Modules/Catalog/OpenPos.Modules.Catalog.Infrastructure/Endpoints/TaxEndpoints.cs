// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.AspNetCore.Mvc;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Modules.Catalog.Application.Taxes;
using OpenPos.Modules.Catalog.Domain;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Json;
using OpenPos.SharedKernel.ValueObjects;
using OpenPos.Web.Http;
using OpenPos.Web.Security;

namespace OpenPos.Modules.Catalog.Infrastructure.Endpoints;

public sealed record CreateTaxRateRequest(
    string Name,
    TaxRateType Type,
    [property: RateString] decimal Rate,
    bool? IsCompound,
    string? FiscalCode,
    DateOnly? ValidFrom,
    DateOnly? ValidTo);

/// <summary>PATCH body: absent leaves a field unchanged; an explicit null clears fiscal_code, valid_from or valid_to.</summary>
public sealed record UpdateTaxRateRequest(
    string? Name,
    TaxRateType? Type,
    [property: RateString] decimal? Rate,
    bool? IsCompound,
    Patchable<string?> FiscalCode,
    Patchable<DateOnly?> ValidFrom,
    Patchable<DateOnly?> ValidTo,
    TaxStatus? Status);

public sealed record CreateTaxProfileRequest(string Name, IReadOnlyList<Guid>? RateIds, bool? IsDefault);

public sealed record UpdateTaxProfileRequest(string? Name, IReadOnlyList<Guid>? RateIds, bool? IsDefault, TaxStatus? Status);

internal static class TaxEndpoints
{
    public static void MapTaxEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var rates = endpoints.MapGroup("/tax-rates").WithTags("Taxes");

        rates.MapGet("/", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListTaxRatesQuery(), ct)).ToHttpResult(list => Results.Ok(new { data = list, next_cursor = (string?)null })))
            .WithSummary("Tax rates")
            .RequirePermission(PermissionCodes.SettingsTaxesManage);

        rates.MapPost("/", async (CreateTaxRateRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CreateTaxRateCommand(body.Name, body.Type, body.Rate, body.IsCompound ?? false, body.FiscalCode, body.ValidFrom, body.ValidTo), ct))
                .ToCreatedResult(r => $"/api/v1/tax-rates/{r.Id}"))
            .WithSummary("Creates a rate; RATE_PERIOD_OVERLAP when another active rate with the same name and fiscal code overlaps its validity")
            .RequirePermission(PermissionCodes.SettingsTaxesManage);

        rates.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetTaxRateQuery(id), ct)).ToHttpResult())
            .WithSummary("A tax rate")
            .RequirePermission(PermissionCodes.SettingsTaxesManage);

        rates.MapPatch("/{id:guid}", async (Guid id, UpdateTaxRateRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new UpdateTaxRateCommand(id, version.Value, new TaxRatePatch(body.Name, body.Type, body.Rate, body.IsCompound, body.FiscalCode, body.ValidFrom, body.ValidTo, body.Status)),
                    ct)).ToHttpResult())
            .WithSummary("Updates a rate; requires If-Match")
            .RequirePermission(PermissionCodes.SettingsTaxesManage)
            .WithIfMatch();

        rates.MapDelete("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DeleteTaxRateCommand(id), ct)).ToHttpResult())
            .WithSummary("Deletes a rate that no profile uses (deactivate it otherwise)")
            .RequirePermission(PermissionCodes.SettingsTaxesManage);

        var profiles = endpoints.MapGroup("/tax-profiles").WithTags("Taxes");

        profiles.MapGet("/", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListTaxProfilesQuery(), ct)).ToHttpResult(list => Results.Ok(new { data = list, next_cursor = (string?)null })))
            .WithSummary("Tax profiles with their rates in application order")
            .RequirePermission(PermissionCodes.SettingsTaxesManage);

        profiles.MapPost("/", async (CreateTaxProfileRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CreateTaxProfileCommand(body.Name, body.RateIds, body.IsDefault), ct)).ToCreatedResult(p => $"/api/v1/tax-profiles/{p.Id}"))
            .WithSummary("Creates a profile (the first one becomes the business default)")
            .RequirePermission(PermissionCodes.SettingsTaxesManage);

        profiles.MapPost("/import-template", async ([FromQuery(Name = "template")] string? template, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ImportTaxTemplateCommand(template ?? string.Empty), ct)).ToHttpResult())
            .WithSummary("Creates the rates and profiles of a template (template=co-dian: IVA 19 %, IVA 5 %, Exento, Excluido, INC 8 %); idempotent")
            .RequirePermission(PermissionCodes.SettingsTaxesManage);

        profiles.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetTaxProfileQuery(id), ct)).ToHttpResult())
            .WithSummary("A tax profile")
            .RequirePermission(PermissionCodes.SettingsTaxesManage);

        profiles.MapPatch("/{id:guid}", async (Guid id, UpdateTaxProfileRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UpdateTaxProfileCommand(id, version.Value, body.Name, body.RateIds, body.IsDefault, body.Status), ct)).ToHttpResult())
            .WithSummary("Updates a profile (name, rates, default flag, status); requires If-Match")
            .RequirePermission(PermissionCodes.SettingsTaxesManage)
            .WithIfMatch();

        profiles.MapDelete("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DeleteTaxProfileCommand(id), ct)).ToHttpResult())
            .WithSummary("Deletes an unused profile; TAX_PROFILE_IN_USE when assigned (deactivate instead), DEFAULT_PROFILE_REQUIRED for the default")
            .RequirePermission(PermissionCodes.SettingsTaxesManage);

        endpoints.MapGet("/products/{id:guid}/effective-tax", async (Guid id, [FromQuery(Name = "at")] DateTimeOffset? at, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetEffectiveTaxQuery(id, at), ct)).ToHttpResult())
            .WithTags("Taxes")
            .WithSummary("The tax profile that applies to the product at an instant, its valid rates and where it comes from (PRODUCT, CATEGORY, PARENT_CATEGORY, DEFAULT)")
            .RequirePermission(PermissionCodes.CatalogRead);
    }
}
