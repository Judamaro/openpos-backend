// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Endpoints;

/// <summary>Body of <c>GET /api/v1/health</c>.</summary>
/// <param name="Status">Always <c>ok</c> while the API answers.</param>
/// <param name="ServerTime">The server instant, so a terminal can measure its clock skew.</param>
internal sealed record ApiHealthResponse(string Status, DateTimeOffset ServerTime);
