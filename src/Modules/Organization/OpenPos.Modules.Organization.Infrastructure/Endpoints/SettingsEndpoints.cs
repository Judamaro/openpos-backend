// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Endpoints;

/// <summary>Minimal API routes of the business settings, logo and currencies.</summary>
internal static class SettingsEndpoints
{
    /// <summary>Maps the settings routes.</summary>
    /// <param name="endpoints">The route builder.</param>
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
                    return BusinessSettingsErrors.LogoNotMultipart().ToProblem();
                }

                var form = await request.ReadFormAsync(ct);
                var file = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
                if (file is null)
                {
                    return BusinessSettingsErrors.LogoFileRequired().ToProblem();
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

/// <summary>Upload limit of the logo endpoint.</summary>
internal static class UploadLogoLimit
{
    /// <summary>Maximum size of the logo in bytes.</summary>
    public const long MaxBytes = 1024 * 1024;
}
