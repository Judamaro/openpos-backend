// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Endpoints;

internal static class ImportExportEndpoints
{
    private static readonly string[] Columns = ["sku", "name", "category_path", "barcode", "price", "cost", "tax_profile", "track_stock", "sell_by", "uom", "low_stock_threshold", "status", "options"];

    public static void MapImportExportEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/imports/products", async (HttpRequest request, IDispatcher dispatcher, CancellationToken ct) =>
            {
                if (request.ContentLength > ImportLimits.MaxBytes + (1024 * 1024))
                {
                    return Error.From(ErrorCodes.FileTooLarge, detail: "The file must not exceed 20 MB").ToProblem();
                }

                if (!request.HasFormContentType)
                {
                    return Error.Validation("file", "send the CSV as multipart/form-data in the 'file' field").ToProblem();
                }

                var form = await request.ReadFormAsync(ct);
                var file = form.Files.GetFile("file");
                if (file is null)
                {
                    return Error.Validation("file", "the 'file' field is required").ToProblem();
                }

                if (file.Length > ImportLimits.MaxBytes)
                {
                    return Error.From(ErrorCodes.FileTooLarge, detail: "The file must not exceed 20 MB").ToProblem();
                }

                var options = ParseOptions(form);
                if (options.IsFailure)
                {
                    return options.Error.ToProblem();
                }

                using var buffer = new MemoryStream();
                await file.CopyToAsync(buffer, ct);
                var result = await dispatcher.Send(new UploadProductImportCommand(buffer.ToArray(), options.Value.Mode, options.Value.Options), ct);
                return result.ToHttpResult(job => Results.Accepted($"/api/v1/imports/{job.Id}", job));
            })
            .WithTags("Imports")
            .WithSummary("Uploads a products CSV (multipart: file, mode CREATE_ONLY|UPDATE_ONLY|UPSERT, delimiter, skip_invalid, create_missing_categories); validation runs in the worker")
            .DisableAntiforgery()
            .WithMetadata(new Microsoft.AspNetCore.Mvc.DisableRequestSizeLimitAttribute())
            .RequirePermission(PermissionCodes.CatalogImport);

        endpoints.MapGet("/imports/templates/products.csv", () =>
                Results.File(Encoding.UTF8.GetBytes(string.Join(',', Columns) + "\r\nBEB-0001,Gaseosa 400 ml,Bebidas > Gaseosas,7702004003508,3500.0000,2100.0000,IVA 19%,true,UNIT,unit,12.000,ACTIVE,\r\n"), "text/csv", "products-template.csv"))
            .WithTags("Imports")
            .WithSummary("CSV template with the header and an example row")
            .RequirePermission(PermissionCodes.CatalogImport);

        endpoints.MapGet("/imports/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetImportJobQuery(id), ct)).ToHttpResult())
            .WithTags("Imports")
            .WithSummary("State and counters of an import job")
            .RequirePermission(PermissionCodes.CatalogImport);

        endpoints.MapGet("/imports/{id:guid}/rows", async (
                    Guid id,
                    [FromQuery] string? status,
                    [FromQuery] string? cursor,
                    [FromQuery] int? limit,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new ListImportRowsQuery(id, status, cursor, limit), ct)).ToHttpResult())
            .WithTags("Imports")
            .WithSummary("Validation result row by row (status VALID|ERROR|WARNING, action CREATE|UPDATE|UNCHANGED|INVALID, values and issues); keyset-paged by row, available until the job is applied")
            .Produces<CursorPage<ImportRowDto>>()
            .RequirePermission(PermissionCodes.CatalogImport);

        endpoints.MapGet("/imports/{id:guid}/errors.csv", async (Guid id, IDispatcher dispatcher, IAssetStore assets, CancellationToken ct) =>
            {
                var job = await dispatcher.Query(new GetImportJobQuery(id), ct);
                if (job.IsFailure)
                {
                    return job.Error.ToProblem();
                }

                if (job.Value.ErrorReportAssetId is not { } assetId || await assets.OpenAsync(assetId, ct) is not { } asset)
                {
                    return Error.NotFound("The job has no error report").ToProblem();
                }

                return Results.Stream(asset.Content, "text/csv", $"import-{id}-errors.csv");
            })
            .WithTags("Imports")
            .WithSummary("Error and warning report of the job (row, column, code, message)")
            .RequirePermission(PermissionCodes.CatalogImport);

        endpoints.MapPost("/imports/{id:guid}/apply", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ApplyImportJobCommand(id), ct)).ToHttpResult(job => Results.Accepted($"/api/v1/imports/{job.Id}", job)))
            .WithTags("Imports")
            .WithSummary("Applies a VALIDATED job in the background (JOB_ALREADY_APPLIED on a second call)")
            .RequirePermission(PermissionCodes.CatalogImport);

        endpoints.MapGet("/exports/products.csv", async Task<IResult> (
                    [FromQuery(Name = "filter[category]")] Guid? category,
                    [FromQuery(Name = "filter[status]")] string? status,
                    IProductExportReader reader,
                    IAuditLog audit,
                    CancellationToken cancellationToken) =>
            {
                var parsed = CatalogEndpoints.ParseStatus(status);
                if (parsed.IsFailure)
                {
                    return parsed.Error.ToProblem();
                }

                await audit.RecordAsync(
                    new AuditEntry("catalog.products.exported", "export", "products.csv", After: new { filter_category = category, filter_status = status }),
                    cancellationToken);

                return Results.Stream(
                    async (stream) =>
                    {
                        await using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), leaveOpen: true);
                        await using var csv = new CsvWriter(writer, new CsvConfiguration(CultureInfo.InvariantCulture));
                        foreach (var column in Columns)
                        {
                            csv.WriteField(column);
                        }

                        await csv.NextRecordAsync();
                        await foreach (var row in reader.StreamAsync(parsed.Value, category, CancellationToken.None))
                        {
                            csv.WriteField(row.Sku);
                            csv.WriteField(row.Name);
                            csv.WriteField(row.CategoryPath);
                            csv.WriteField(row.Barcode);
                            csv.WriteField(row.Price.ToString("F4", CultureInfo.InvariantCulture));
                            csv.WriteField(row.Cost.ToString("F4", CultureInfo.InvariantCulture));
                            csv.WriteField(row.TaxProfile);
                            csv.WriteField(row.TrackStock ? "true" : "false");
                            csv.WriteField(row.SellBy);
                            csv.WriteField(row.Uom);
                            csv.WriteField(row.LowStockThreshold?.ToString("F3", CultureInfo.InvariantCulture) ?? string.Empty);
                            csv.WriteField(row.Status);
                            csv.WriteField(row.Options);
                            await csv.NextRecordAsync();
                        }

                        await csv.FlushAsync();
                    },
                    "text/csv; charset=utf-8",
                    "products.csv");
            })
            .WithTags("Imports")
            .WithSummary("Streams the catalog as CSV, one row per variant (same columns as the import plus options, written as Talla=M;Color=Rojo and not accepted by the import); filter[category] includes subcategories, filter[status]=active|archived")
            .RequirePermission(PermissionCodes.CatalogExport);
    }

    private static Result<(ImportMode Mode, ImportOptions Options)> ParseOptions(IFormCollection form)
    {
        var modeText = form["mode"].ToString().Trim().ToUpperInvariant();
        ImportMode mode;
        switch (modeText)
        {
            case "" or "UPSERT":
                mode = ImportMode.Upsert;
                break;
            case "CREATE_ONLY":
                mode = ImportMode.CreateOnly;
                break;
            case "UPDATE_ONLY":
                mode = ImportMode.UpdateOnly;
                break;
            default:
                return Error.Validation("mode", "must be CREATE_ONLY, UPDATE_ONLY or UPSERT");
        }

        var delimiterText = form["delimiter"].ToString();
        if (delimiterText is not ("" or "," or ";"))
        {
            return Error.Validation("delimiter", "must be , or ;");
        }

        var skip = form["skip_invalid"].ToString().Equals("true", StringComparison.OrdinalIgnoreCase);
        var create = form["create_missing_categories"].ToString().Equals("true", StringComparison.OrdinalIgnoreCase);
        return (mode, new ImportOptions(delimiterText.Length == 0 ? ',' : delimiterText[0], skip, create));
    }
}
