// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Services;

/// <summary>Claims added by the API key authentication handler.</summary>
internal static class ApiKeyClaims
{
    /// <summary>Claim that carries the identifier of the API key.</summary>
    public const string ApiKeyId = OpenPosClaims.ApiKeyId;

    /// <summary>Claim that carries the space-separated scopes of the API key.</summary>
    public const string Scopes = "api_key_scopes";
}
