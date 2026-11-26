// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.AspNetCore.Mvc;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Modules.Catalog.Application.Pos;
using OpenPos.SharedKernel;
using OpenPos.Web.Http;
using OpenPos.Web.Security;

namespace OpenPos.Modules.Catalog.Infrastructure.Endpoints;

internal static class PosEndpoints
{
    public static void MapPosEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var pos = endpoints.MapGroup("/pos").WithTags("POS catalog");

        pos.MapGet("/lookup", async ([FromQuery(Name = "code")] string? code, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new PosLookupQuery(code ?? string.Empty), ct)).ToHttpResult())
            .WithSummary("Resolves a scanned code: barcode, then SKU, then scale barcode (CODE_NOT_FOUND, CODE_AMBIGUOUS)")
            .RequirePermission(PermissionCodes.PosCatalogRead);

        pos.MapGet("/search", async (
                    [FromQuery(Name = "q")] string? q,
                    [FromQuery(Name = "limit")] int? limit,
                    [FromQuery(Name = "category_id")] Guid? categoryId,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new PosSearchQuery(q ?? string.Empty, limit, categoryId), ct)).ToHttpResult(list => Results.Ok(new { data = list, next_cursor = (string?)null })))
            .WithSummary("Text search (accent-insensitive, prefix per word) over name, brand and SKU; exact matches first, then 30-day sales")
            .RequirePermission(PermissionCodes.PosCatalogRead);

        pos.MapGet("/catalog-snapshot", async (
                    [FromQuery(Name = "since")] string? since,
                    [FromQuery(Name = "limit")] int? limit,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new CatalogSnapshotQuery(since, limit), ct)).ToHttpResult())
            .WithSummary("Variants changed and removed since an opaque cursor (updated_at, id keyset); pass next_cursor back until has_more is false")
            .RequirePermission(PermissionCodes.PosCatalogRead);
    }
}
