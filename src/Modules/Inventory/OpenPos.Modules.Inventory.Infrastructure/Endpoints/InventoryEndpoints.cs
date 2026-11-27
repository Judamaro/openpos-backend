// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.AspNetCore.Mvc;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Modules.Inventory.Application.Adjustments;
using OpenPos.Modules.Inventory.Application.Imports;
using OpenPos.Modules.Inventory.Application.Stock;
using OpenPos.Modules.Inventory.Infrastructure.Services;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Json;
using OpenPos.SharedKernel.Results;
using OpenPos.Web.Http;
using OpenPos.Web.Security;

namespace OpenPos.Modules.Inventory.Infrastructure.Endpoints;

public sealed record AdjustmentLineRequest(Guid VariantId, [property: QuantityString] decimal QuantityDelta, [property: MoneyString] decimal? UnitCost);

public sealed record CreateAdjustmentRequest(Guid? Id, Guid? BranchId, string? ReasonCode, string? Note, IReadOnlyList<AdjustmentLineRequest>? Lines, bool? Post);

public sealed record ReverseAdjustmentRequest(string? Note);

public sealed record ResolveDiscrepancyRequest(string? Note);

/// <summary>PATCH body. <c>low_stock_threshold</c> is required: a number sets the branch override, <c>null</c> clears it, 0 disables alerts.</summary>
public sealed record SetThresholdRequest(Patchable<decimal?> LowStockThreshold);

public sealed record UpdateInventorySettingsRequest([property: MoneyString] decimal AdjustmentApprovalThreshold);

internal static class InventoryEndpoints
{
    public static void MapInventoryEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var stock = endpoints.MapGroup("/stock").WithTags("Stock");

        stock.MapGet("/", async (
                    [FromQuery(Name = "branch_id")] Guid? branchId,
                    [FromQuery(Name = "filter[low]")] bool? low,
                    [FromQuery(Name = "q")] string? q,
                    [FromQuery(Name = "limit")] int? limit,
                    [FromQuery(Name = "cursor")] string? cursor,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new ListStockQuery(branchId, low ?? false, q, limit, cursor), ct)).ToHttpResult())
            .WithSummary("Stock per variant in a branch (branch_id defaults to the token's branch); filter[low]=true keeps those at or below their threshold; q matches SKU or name")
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
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new ListStockMovementsQuery(branchId, variantId, limit, cursor), ct)).ToHttpResult())
            .WithSummary("Movements of a variant in a branch, newest first (cursor pagination)")
            .RequirePermission(PermissionCodes.InventoryRead);

        stock.MapPatch("/{variantId:guid}/threshold", async (
                    Guid variantId,
                    [FromQuery(Name = "branch_id")] Guid? branchId,
                    SetThresholdRequest body,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                body.LowStockThreshold.IsSet
                    ? (await dispatcher.Send(new SetStockThresholdCommand(branchId, variantId, body.LowStockThreshold.Value), ct)).ToHttpResult()
                    : Error.Validation("low_stock_threshold", "is required (a number, or null to clear the branch override)", "required").ToProblem())
            .WithSummary("Overrides the low-stock threshold of the variant in the branch (null clears the override, 0 disables alerts)")
            .RequirePermission(PermissionCodes.InventorySettingsUpdate);

        var adjustments = endpoints.MapGroup("/stock-adjustments").WithTags("Stock adjustments");

        adjustments.MapPost("/", async (CreateAdjustmentRequest body, IdempotencyKey key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new CreateStockAdjustmentCommand(
                        body.Id,
                        body.BranchId,
                        body.ReasonCode,
                        body.Note,
                        [.. (body.Lines ?? []).Select(l => new AdjustmentLineInput(l.VariantId, l.QuantityDelta, l.UnitCost))],
                        body.Post ?? false,
                        key.Value),
                    ct)).ToCreatedResult(a => $"/api/v1/stock-adjustments/{a.Id}"))
            .WithSummary("Creates an adjustment as DRAFT, or POSTED atomically with post=true (REASON_REQUIRED, INSUFFICIENT_STOCK, NOT_TRACKED, ADJUSTMENT_APPROVAL_REQUIRED above the value threshold)")
            .RequirePermission(PermissionCodes.InventoryAdjust)
            .WithIdempotencyKey();

        adjustments.MapGet("/", async (
                    [FromQuery(Name = "branch_id")] Guid? branchId,
                    [FromQuery(Name = "status")] string? status,
                    [FromQuery(Name = "limit")] int? limit,
                    [FromQuery(Name = "cursor")] string? cursor,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new ListStockAdjustmentsQuery(branchId, status, limit, cursor), ct)).ToHttpResult())
            .WithSummary("Adjustments of a branch, newest first")
            .RequirePermission(PermissionCodes.InventoryRead);

        adjustments.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetStockAdjustmentQuery(id), ct)).ToHttpResult())
            .WithSummary("An adjustment with its lines")
            .RequirePermission(PermissionCodes.InventoryRead);

        adjustments.MapPost("/{id:guid}/post", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PostStockAdjustmentCommand(id), ct)).ToHttpResult())
            .WithSummary("Posts a DRAFT adjustment atomically with its stock movements")
            .RequirePermission(PermissionCodes.InventoryAdjust);

        adjustments.MapPost("/{id:guid}/reverse", async (Guid id, ReverseAdjustmentRequest? body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ReverseStockAdjustmentCommand(id, body?.Note), ct)).ToCreatedResult(a => $"/api/v1/stock-adjustments/{a.Id}"))
            .WithSummary("Reverses a POSTED adjustment with an inverse adjustment that references it; the original becomes REVERSED")
            .RequirePermission(PermissionCodes.InventoryAdjust);

        endpoints.MapGet("/adjustment-reasons", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListAdjustmentReasonsQuery(), ct)).ToHttpResult(list => Results.Ok(new { data = list, next_cursor = (string?)null })))
            .WithTags("Stock adjustments")
            .WithSummary("The reasons of the adjustment catalog")
            .RequirePermission(PermissionCodes.InventoryRead);

        endpoints.MapPost("/imports/initial-stock", async (
                    HttpRequest request,
                    [FromQuery(Name = "branch_id")] Guid? branchId,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                {
                    if (request.ContentLength > InitialStockLimits.MaxBytes + (1024 * 1024))
                    {
                        return Error.From(ErrorCodes.FileTooLarge, detail: "The file must not exceed 5 MB").ToProblem();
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

                    if (file.Length > InitialStockLimits.MaxBytes)
                    {
                        return Error.From(ErrorCodes.FileTooLarge, detail: "The file must not exceed 5 MB").ToProblem();
                    }

                    using var buffer = new MemoryStream();
                    await file.CopyToAsync(buffer, ct);
                    var rows = InitialStockCsv.Parse(buffer.ToArray());
                    if (rows.IsFailure)
                    {
                        return rows.Error.ToProblem();
                    }

                    return (await dispatcher.Send(new ImportInitialStockCommand(branchId, rows.Value), ct)).ToHttpResult();
                })
            .WithTags("Imports")
            .WithSummary("Initial stock from a CSV (multipart 'file': sku, quantity, unit_cost). Synchronous, up to 10,000 rows or 5 MB; all or nothing (INITIAL_STOCK_NOT_ALLOWED when a variant already has movements)")
            .DisableAntiforgery()
            .RequirePermission(PermissionCodes.InventoryAdjust);

        var discrepancies = endpoints.MapGroup("/stock-discrepancies").WithTags("Stock discrepancies");

        discrepancies.MapGet("/", async (
                    [FromQuery(Name = "branch_id")] Guid? branchId,
                    [FromQuery(Name = "status")] string? status,
                    [FromQuery(Name = "limit")] int? limit,
                    [FromQuery(Name = "cursor")] string? cursor,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new ListStockDiscrepanciesQuery(branchId, status, limit, cursor), ct)).ToHttpResult())
            .WithSummary("Discrepancies left by offline sales; status=OPEN|RESOLVED")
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
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new ListStockAlertsQuery(branchId, status, limit, cursor), ct)).ToHttpResult())
            .WithSummary("Low-stock alerts; status=ACTIVE|CLEARED|DISMISSED")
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

        settings.MapPut("/", async (UpdateInventorySettingsRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UpdateInventorySettingsCommand(body.AdjustmentApprovalThreshold), ct)).ToHttpResult())
            .WithSummary("Sets the adjustment approval threshold (default 500000)")
            .RequirePermission(PermissionCodes.InventorySettingsUpdate);
    }
}
