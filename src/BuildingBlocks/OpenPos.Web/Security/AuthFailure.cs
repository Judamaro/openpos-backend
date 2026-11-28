// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Security;

/// <summary>Authentication handlers that fail with a specific code (API_KEY_INVALID, ...) leave it here so the 401 carries it.</summary>
public static class AuthFailure
{
    /// <summary>The <c>HttpContext.Items</c> key under which the handler stores the <see cref="Error"/>.</summary>
    public const string ItemKey = "openpos.auth_error";
}
