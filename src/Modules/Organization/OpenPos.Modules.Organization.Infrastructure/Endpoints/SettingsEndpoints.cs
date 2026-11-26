// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Modules.Organization.Application.Settings;
using OpenPos.Modules.Organization.Domain;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.ValueObjects;
using OpenPos.Web.Http;
using OpenPos.SharedKernel.Json;
using OpenPos.Web.Json;
using OpenPos.Web.Security;

namespace OpenPos.Modules.Organization.Infrastructure.Endpoints;

public sealed record BusinessSettingsResponse(
    string LegalName,
    string? TradeName,
    string TaxId,
    string? Address,
    string? City,
    string CountryCode,
    string BaseCurrency,
    string Timezone,
    string Locale,
    bool PricesIncludeTax,
    RoundingMode RoundingMode,
    [property: MoneyString] decimal? CashRoundingIncrement,
    bool RequireDiscountReason,
    Guid? LogoAssetId,
    Guid? LogoMonoAssetId,
    bool SetupCompleted,
    bool CurrencyLocked,
    int Version) : IVersioned
{
    public static BusinessSettingsResponse From(BusinessSettingsDto d) => new(
        d.LegalName,
        d.TradeName,
        d.TaxId,
        d.Address,
        d.City,
        d.CountryCode,
        d.BaseCurrency,
        d.Timezone,
        d.Locale,
        d.PricesIncludeTax,
        d.RoundingMode,
        d.CashRoundingIncrement,
        d.RequireDiscountReason,
        d.LogoAssetId,
        d.LogoMonoAssetId,
        d.SetupCompleted,
        d.CurrencyLocked,
        d.Version);
}

/// <summary>PATCH body. Absent or null leaves the field unchanged; "" clears an optional text; <c>0</c> clears the cash rounding increment.</summary>
public sealed record BusinessSettingsPatchRequest(
    string? LegalName,
    string? TradeName,
    string? TaxId,
    string? Address,
    string? City,
    string? CountryCode,
    string? BaseCurrency,
    string? Timezone,
    string? Locale,
    bool? PricesIncludeTax,
    RoundingMode? RoundingMode,
    [property: MoneyString] decimal? CashRoundingIncrement,
    bool? RequireDiscountReason)
{
    public BusinessSettingsPatch ToPatch() => new(
        LegalName,
        TradeName,
        TaxId,
        Address,
        City,
        CountryCode,
        BaseCurrency,
        Timezone,
        Locale,
        PricesIncludeTax,
        RoundingMode,
        CashRoundingIncrement,
        RequireDiscountReason);
}

internal static class SettingsEndpoints
{
    public static void MapSettingsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/settings/business").WithTags("Settings");

        group.MapGet("/", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetBusinessSettingsQuery(), ct)).Map(BusinessSettingsResponse.From).ToHttpResult())
            .WithSummary("Reads the business settings (ETag carries the version)")
            .RequirePermission(PermissionCodes.SettingsBusinessRead);

        group.MapPatch("/", async (BusinessSettingsPatchRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UpdateBusinessSettingsCommand(version.Value, body.ToPatch()), ct)).Map(BusinessSettingsResponse.From).ToHttpResult())
            .WithSummary("Partially updates the business settings; requires If-Match")
            .RequirePermission(PermissionCodes.SettingsBusinessUpdate)
            .WithIfMatch();

        group.MapPut("/logo", async (HttpRequest request, IDispatcher dispatcher, CancellationToken ct) =>
            {
                if (!request.HasFormContentType)
                {
                    return Error.From(ErrorCodes.LogoInvalidType, detail: "Send the logo as multipart/form-data in the 'file' field").ToProblem();
                }

                var form = await request.ReadFormAsync(ct);
                var file = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
                if (file is null)
                {
                    return Error.Validation("file", "is required").ToProblem();
                }

                // Never buffer more than one byte over the limit: the handler answers LOGO_TOO_LARGE.
                var buffer = new byte[Math.Min(file.Length, UploadLogoLimit.MaxBytes + 1)];
                await using (var stream = file.OpenReadStream())
                {
                    await stream.ReadExactlyAsync(buffer, ct);
                }

                return (await dispatcher.Send(new UploadLogoCommand(buffer), ct)).ToHttpResult();
            })
            .WithSummary("Uploads the logo (multipart/form-data, PNG/JPG/SVG up to 1 MB); a 384 px monochrome PNG is generated for thermal printers")
            .RequirePermission(PermissionCodes.SettingsBusinessUpdate);

        endpoints.MapGet("/currencies", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListCurrenciesQuery(), ct)).ToHttpResult(list => Results.Ok(new { data = list })))
            .WithTags("Settings")
            .WithSummary("ISO 4217 currencies")
            .RequireAuthenticatedUser();

        endpoints.MapGet("/currencies/{code}/denominations", async (string code, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetDenominationsQuery(code), ct)).ToHttpResult(list => Results.Ok(new { data = list })))
            .WithTags("Settings")
            .WithSummary("Bills and coins of a currency, largest first")
            .RequireAuthenticatedUser();
    }
}

internal static class UploadLogoLimit
{
    public const long MaxBytes = 1024 * 1024;
}
