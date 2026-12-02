// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Endpoints;

/// <summary>Body of <c>GET /api/v1/system/version</c>.</summary>
/// <param name="Version">SemVer version of the product without build metadata, from the git tag.</param>
/// <param name="Commit">Git commit the build was made from, or null when unknown.</param>
/// <param name="ApiVersion">Version of the HTTP API (the <c>/api/v1</c> prefix), independent of the product version.</param>
internal sealed record SystemVersionResponse(string Version, string? Commit, string ApiVersion);
