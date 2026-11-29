// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Endpoints;

/// <summary>Minimal API endpoints of the printers and the print templates (TIC-01).</summary>
internal static class PrintingEndpoints
{
    public static void MapPrintingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        MapPrinters(endpoints);
        MapTemplates(endpoints);
    }

    private static void MapPrinters(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/printers").WithTags("Printing");

        group.MapGet("/", async ([FromQuery(Name = "branch_id")] Guid? branchId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListPrintersQuery(branchId), ct)).ToHttpResult(list => Results.Ok(new { data = list, next_cursor = (string?)null })))
            .WithSummary("The printers (the POS picks one for format=escpos)")
            .RequireAuthenticatedUser();

        group.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetPrinterQuery(id), ct)).ToHttpResult())
            .WithSummary("A printer")
            .RequireAuthenticatedUser();

        group.MapPost("/", async (CreatePrinterRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CreatePrinterCommand(body.Id, body.BranchId, body.Name, body.ConnectionType, body.Address, body.PaperWidth ?? 80, body.Codepage), ct))
                    .ToCreatedResult(printer => $"/api/v1/printers/{printer.Id}"))
            .WithSummary("Creates a printer")
            .RequirePermission(PermissionCodes.SettingsPrintingManage);

        group.MapPatch("/{id:guid}", async (Guid id, UpdatePrinterRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UpdatePrinterCommand(id, version.Value, body.Name, body.ConnectionType, body.Address, body.PaperWidth, body.Codepage, body.Status), ct)).ToHttpResult())
            .WithSummary("Updates a printer; requires If-Match")
            .RequirePermission(PermissionCodes.SettingsPrintingManage)
            .WithIfMatch();

        group.MapDelete("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DeletePrinterCommand(id), ct)).ToHttpResult())
            .WithSummary("Deletes a printer")
            .RequirePermission(PermissionCodes.SettingsPrintingManage);
    }

    private static void MapTemplates(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/print-templates").WithTags("Printing");

        group.MapGet("/", async (string? type, [FromQuery(Name = "paper_width")] int? paperWidth, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListPrintTemplatesQuery(type, paperWidth), ct)).ToHttpResult(list => Results.Ok(new { data = list, next_cursor = (string?)null })))
            .WithSummary("The print templates")
            .RequireAuthenticatedUser();

        group.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetPrintTemplateQuery(id), ct)).ToHttpResult())
            .WithSummary("A print template")
            .RequireAuthenticatedUser();

        group.MapPost("/", async (CreatePrintTemplateRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CreatePrintTemplateCommand(body.Id, body.Type, body.Name, body.Body, body.IsDefault ?? false, body.PaperWidth ?? 80, body.RegisterId), ct))
                    .ToCreatedResult(template => $"/api/v1/print-templates/{template.Id}"))
            .WithSummary("Creates a template; TEMPLATE_INVALID carries the line and column of a syntax problem")
            .RequirePermission(PermissionCodes.SettingsPrintingManage);

        group.MapPatch("/{id:guid}", async (Guid id, UpdatePrintTemplateRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UpdatePrintTemplateCommand(id, version.Value, body.Name, body.Body, body.IsDefault, body.PaperWidth, body.RegisterId), ct)).ToHttpResult())
            .WithSummary("Updates a template; requires If-Match")
            .RequirePermission(PermissionCodes.SettingsPrintingManage)
            .WithIfMatch();

        group.MapDelete("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DeletePrintTemplateCommand(id), ct)).ToHttpResult())
            .WithSummary("Deletes a template")
            .RequirePermission(PermissionCodes.SettingsPrintingManage);

        group.MapPost("/{id:guid}/preview", async (Guid id, PreviewTemplateRequest? body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new PreviewPrintTemplateQuery(id, body?.PrinterId), ct)).ToHttpResult())
            .WithSummary("Renders the template with a sample sale: text and ESC/POS (Base64)")
            .RequirePermission(PermissionCodes.SettingsPrintingManage);
    }
}
