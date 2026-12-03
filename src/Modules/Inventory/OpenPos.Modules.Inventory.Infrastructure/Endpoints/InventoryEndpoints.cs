// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Endpoints;

/// <summary>Minimal API routes of the Inventory module.</summary>
internal static class InventoryEndpoints
{
    /// <summary>Maps stock, adjustments, imports, discrepancies, alerts and settings routes.</summary>
    /// <param name="endpoints">The route builder.</param>
    public static void MapInventoryEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var stock = endpoints.MapGroup("/stock").WithTags("Stock");

        stock.MapGet("/", async (
                    [FromQuery(Name = "branch_id")] Guid? branchId,
                    [FromQuery(Name = "filter[low]")] bool? low,
                    [FromQuery(Name = "q")] string? q,
                    [FromQuery(Name = "limit")] int? limit,
                    [FromQuery(Name = "cursor")] string? cursor,
                    [FromQuery(Name = "sort")] string? sort,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new ListStockQuery(branchId, low ?? false, q, limit, cursor, sort), ct)).ToHttpResult())
            .WithSummary("Stock per variant in a branch (branch_id defaults to the token's branch); filter[low]=true keeps those at or below their threshold; q matches SKU or name")
            .WithSort(InventoryQueries.StockSort.Description)
            .RequirePermission(PermissionCodes.InventoryRead);

        stock.MapGet("/reorder-suggestions", async ([FromQuery(Name = "branch_id")] Guid? branchId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ReorderSuggestionsQuery(branchId), ct)).ToHttpResult(list => Results.Ok(new { data = list, next_cursor = (string?)null })))
            .WithSummary("Variants at or below their threshold with the average daily sales of the last 30 days")
            .RequirePermission(PermissionCodes.InventoryRead);

        stock.MapGet("/{variantId:guid}/movements", async (
                    Guid variantId,
                    [FromQuery(Name = "branch_id")] Guid? branchId,
                    [FromQuery(Name = "limit")] int? limit,
                    [FromQuery(Name = "cursor")] string? cursor,
                    [FromQuery(Name = "sort")] string? sort,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new ListStockMovementsQuery(branchId, variantId, limit, cursor, sort), ct)).ToHttpResult())
            .WithSummary("Movements of a variant in a branch, newest first (cursor pagination)")
            .WithSort(InventoryQueries.MovementSort.Description)
            .RequirePermission(PermissionCodes.InventoryRead);

        stock.MapPatch("/{variantId:guid}/threshold", async (
                    Guid variantId,
                    [FromQuery(Name = "branch_id")] Guid? branchId,
                    SetThresholdRequest body,
                    ExpectedVersion version,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                body.LowStockThreshold.IsSet
                    ? (await dispatcher.Send(new SetStockThresholdCommand(branchId, variantId, body.LowStockThreshold.Value, version.Value), ct)).ToHttpResult()
                    : StockLevelErrors.ThresholdRequired().ToProblem())
            .WithSummary("Overrides the low-stock threshold of the variant in the branch (null clears the override, 0 disables alerts); requires the If-Match of the stock level")
            .RequirePermission(PermissionCodes.InventorySettingsUpdate)
            .WithIfMatch();

        var adjustments = endpoints.MapGroup("/stock-adjustments").WithTags("Stock adjustments");

        adjustments.MapPost("/", async (CreateAdjustmentRequest body, IdempotencyKey key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new CreateStockAdjustmentCommand(
                        body.Id,
                        body.BranchId,
                        body.ReasonCode,
                        body.Note,
                        [.. (body.Lines ?? []).Select(line => new AdjustmentLineInput(line.VariantId, line.QuantityDelta, line.UnitCost))],
                        body.Post ?? false,
                        key.Value),
                    ct)).ToCreatedResult(adjustment => $"/api/v1/stock-adjustments/{adjustment.Id}"))
            .WithSummary("Creates an adjustment as DRAFT, or POSTED atomically with post=true (REASON_REQUIRED, INSUFFICIENT_STOCK, NOT_TRACKED, ADJUSTMENT_APPROVAL_REQUIRED above the value threshold)")
            .RequirePermission(PermissionCodes.InventoryAdjust)
            .RequiresHandlerPermission(PermissionCodes.InventoryAdjustApprove)
            .WithIdempotencyKey();

        adjustments.MapGet("/", async (
                    [FromQuery(Name = "branch_id")] Guid? branchId,
                    [FromQuery(Name = "status")] string? status,
                    [FromQuery(Name = "limit")] int? limit,
                    [FromQuery(Name = "cursor")] string? cursor,
                    [FromQuery(Name = "sort")] string? sort,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new ListStockAdjustmentsQuery(branchId, status, limit, cursor, sort), ct)).ToHttpResult())
            .WithSummary("Adjustments of a branch, newest first")
            .WithSort(InventoryQueries.AdjustmentSort.Description)
            .RequirePermission(PermissionCodes.InventoryRead);

        adjustments.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetStockAdjustmentQuery(id), ct)).ToHttpResult())
            .WithSummary("An adjustment with its lines")
            .RequirePermission(PermissionCodes.InventoryRead);

        adjustments.MapPost("/{id:guid}/post", async (Guid id, IdempotencyKey key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PostStockAdjustmentCommand(id, key.Value), ct)).ToHttpResult())
            .WithSummary("Posts a DRAFT adjustment atomically with its stock movements")
            .RequirePermission(PermissionCodes.InventoryAdjust)
            .RequiresHandlerPermission(PermissionCodes.InventoryAdjustApprove)
            .WithIdempotencyKey();

        adjustments.MapPost("/{id:guid}/reverse", async (Guid id, ReverseAdjustmentRequest? body, IdempotencyKey key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ReverseStockAdjustmentCommand(id, body?.Note, key.Value), ct)).ToCreatedResult(adjustment => $"/api/v1/stock-adjustments/{adjustment.Id}"))
            .WithSummary("Reverses a POSTED adjustment with an inverse adjustment that references it; the original becomes REVERSED")
            .RequirePermission(PermissionCodes.InventoryAdjust)
            .WithIdempotencyKey();

        endpoints.MapGet("/adjustment-reasons", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListAdjustmentReasonsQuery(), ct)).ToHttpResult(list => Results.Ok(new { data = list, next_cursor = (string?)null })))
            .WithTags("Stock adjustments")
            .WithSummary("The reasons of the adjustment catalog")
            .RequirePermission(PermissionCodes.InventoryRead);

        endpoints.MapPost("/imports/initial-stock", async (
                    HttpRequest request,
                    [FromQuery(Name = "branch_id")] Guid? branchId,
                    IdempotencyKey key,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                {
                    if (request.ContentLength > InitialStockLimits.MaxBytes + (1024 * 1024))
                    {
                        return StockImportErrors.FileTooLarge().ToProblem();
                    }

                    if (!request.HasFormContentType)
                    {
                        return StockImportErrors.NotMultipart().ToProblem();
                    }

                    var form = await request.ReadFormAsync(ct);
                    var file = form.Files.GetFile("file");
                    if (file is null)
                    {
                        return StockImportErrors.FileRequired().ToProblem();
                    }

                    if (file.Length > InitialStockLimits.MaxBytes)
                    {
                        return StockImportErrors.FileTooLarge().ToProblem();
                    }

                    using var buffer = new MemoryStream();
                    await file.CopyToAsync(buffer, ct);
                    var bytes = buffer.ToArray();
                    var rows = InitialStockCsv.Parse(bytes);
                    if (rows.IsFailure)
                    {
                        return rows.Error.ToProblem();
                    }

                    return (await dispatcher.Send(new ImportInitialStockCommand(branchId, rows.Value, key.Value), ct)).ToHttpResult();
                })
            .WithTags("Imports")
            .WithSummary("Initial stock from a CSV (multipart 'file': sku, quantity, unit_cost). Synchronous, up to 10,000 rows or 5 MB; all or nothing (INITIAL_STOCK_NOT_ALLOWED when a variant already has movements)")
            .DisableAntiforgery()
            .RequirePermission(PermissionCodes.InventoryAdjust)
            .WithIdempotencyKey();

        var discrepancies = endpoints.MapGroup("/stock-discrepancies").WithTags("Stock discrepancies");

        discrepancies.MapGet("/", async (
                    [FromQuery(Name = "branch_id")] Guid? branchId,
                    [FromQuery(Name = "status")] string? status,
                    [FromQuery(Name = "limit")] int? limit,
                    [FromQuery(Name = "cursor")] string? cursor,
                    [FromQuery(Name = "sort")] string? sort,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new ListStockDiscrepanciesQuery(branchId, status, limit, cursor, sort), ct)).ToHttpResult())
            .WithSummary("Discrepancies left by offline sales; status=OPEN|RESOLVED")
            .WithSort(InventoryQueries.DiscrepancySort.Description)
            .RequirePermission(PermissionCodes.InventoryRead);

        discrepancies.MapPost("/{id:guid}/resolve", async (Guid id, ResolveDiscrepancyRequest? body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ResolveStockDiscrepancyCommand(id, body?.Note), ct)).ToHttpResult())
            .WithSummary("Marks an OPEN discrepancy as RESOLVED")
            .RequirePermission(PermissionCodes.InventoryAdjust);

        var alerts = endpoints.MapGroup("/stock-alerts").WithTags("Stock alerts");

        alerts.MapGet("/", async (
                    [FromQuery(Name = "branch_id")] Guid? branchId,
                    [FromQuery(Name = "status")] string? status,
                    [FromQuery(Name = "limit")] int? limit,
                    [FromQuery(Name = "cursor")] string? cursor,
                    [FromQuery(Name = "sort")] string? sort,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new ListStockAlertsQuery(branchId, status, limit, cursor, sort), ct)).ToHttpResult())
            .WithSummary("Low-stock alerts; status=ACTIVE|CLEARED|DISMISSED")
            .WithSort(InventoryQueries.AlertSort.Description)
            .RequirePermission(PermissionCodes.InventoryRead);

        alerts.MapPost("/{id:guid}/dismiss", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DismissStockAlertCommand(id), ct)).ToHttpResult())
            .WithSummary("Dismisses an ACTIVE alert (it stays dismissed until stock rises above the threshold and falls again)")
            .RequirePermission(PermissionCodes.InventoryRead);

        var settings = endpoints.MapGroup("/settings/inventory").WithTags("Inventory settings");

        settings.MapGet("/", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetInventorySettingsQuery(), ct)).ToHttpResult())
            .WithSummary("Inventory settings: the value above which an adjustment needs approval")
            .RequirePermission(PermissionCodes.InventoryRead);

        settings.MapPut("/", async (UpdateInventorySettingsRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UpdateInventorySettingsCommand(body.AdjustmentApprovalThreshold, version.Value), ct)).ToHttpResult())
            .WithSummary("Sets the adjustment approval threshold (default 500000); requires If-Match (0 while nothing is stored)")
            .RequirePermission(PermissionCodes.InventorySettingsUpdate)
            .WithIfMatch();
    }
}
