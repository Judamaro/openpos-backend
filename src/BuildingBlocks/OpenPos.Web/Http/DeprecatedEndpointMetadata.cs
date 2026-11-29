// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Http;

/// <summary>Marks an endpoint as deprecated (API-01 RN-4); see <see cref="DeprecationMiddleware"/>. No v1 endpoint uses it yet.</summary>
/// <param name="Since">When the endpoint was deprecated.</param>
/// <param name="Sunset">When it will be removed, if known.</param>
public sealed record DeprecatedEndpointMetadata(DateTimeOffset Since, DateTimeOffset? Sunset = null);
