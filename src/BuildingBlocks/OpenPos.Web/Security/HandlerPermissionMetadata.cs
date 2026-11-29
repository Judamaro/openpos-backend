// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Security;

/// <summary>
/// The handler of the endpoint evaluates these permissions itself, depending on the request (a sale above the role limit, a void of a
/// closed session...). They are documentation only (OpenAPI <c>x-permission-conditional</c>): enforcement stays in the handler.
/// </summary>
/// <param name="Permissions">The permission codes the handler may require.</param>
public sealed record HandlerPermissionMetadata(IReadOnlyList<string> Permissions);
