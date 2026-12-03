// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.OpenApi;

/// <summary>Marks a list endpoint that accepts <c>?sort=</c>; the description (allowed fields, default) goes on the OpenAPI parameter.</summary>
/// <param name="Description">Text of the <c>sort</c> parameter.</param>
public sealed record SortableEndpointMetadata(string Description);
