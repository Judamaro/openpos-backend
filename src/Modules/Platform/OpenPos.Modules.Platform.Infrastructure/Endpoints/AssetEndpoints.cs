// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Endpoints;

/// <summary>Minimal API endpoint that serves stored assets, so <c>image_url</c> and the logo URLs resolve.</summary>
internal static class AssetEndpoints
{
    /// <summary>Maps <c>GET /assets/{id}</c>.</summary>
    /// <param name="endpoints">The route builder.</param>
    public static void MapAssetEndpoints(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/assets/{id:guid}", async Task<IResult> (Guid id, HttpContext context, IAssetStore assets, CancellationToken cancellationToken) =>
            {
                var asset = await assets.OpenAsync(id, cancellationToken);

                // Only images (logos, product pictures) are readable by every signed-in user. Other assets (audit archives, export bundles)
                // are served by their own routes under their own permission; they look like missing ones here.
                if (asset is null || !asset.Info.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                {
                    if (asset is not null)
                    {
                        await asset.DisposeAsync();
                    }

                    return Error.NotFound("Asset not found").ToProblem();
                }

                context.Response.Headers.CacheControl = "private, max-age=3600";
                context.Response.Headers.ETag = $"\"{asset.Info.Sha256}\"";
                context.Response.Headers.XContentTypeOptions = "nosniff";

                // An SVG served from the API origin must never run scripts.
                context.Response.Headers.ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; sandbox";
                return Results.File(asset.Content, asset.Info.ContentType);
            })
            .WithTags("Assets")
            .WithSummary("The bytes of a stored image (logo, product picture) with its content type; any authenticated user. Other asset kinds answer 404")
            .WithErrorCodes(ErrorCodes.NotFound)
            .RequireAuthenticatedUser();
}
