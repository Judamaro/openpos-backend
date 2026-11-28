// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Security;

/// <summary>Authentication scheme names of the API host.</summary>
public static class OpenPosAuthSchemes
{
    /// <summary>Policy scheme that forwards to <see cref="ApiKey"/> or to the JWT bearer handler depending on the Authorization header.</summary>
    public const string Selector = "OpenPos";

    /// <summary>Scheme of the API key authentication handler.</summary>
    public const string ApiKey = "ApiKey";

    /// <summary>API keys are sent as <c>Authorization: Bearer pos_sk_&lt;id&gt;_&lt;secret&gt;</c>.</summary>
    public const string ApiKeyBearerPrefix = "Bearer pos_sk_";
}
