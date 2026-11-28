// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Security;

/// <summary>Hook for the Identity module: reports tokens whose <c>perm_version</c> is outdated (rendered as 401 TOKEN_STALE).</summary>
public interface ITokenFreshnessCheck
{
    /// <summary>Checks whether the token behind the principal is stale.</summary>
    /// <param name="user">The authenticated principal.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns><see langword="true"/> when the token must be rejected as stale.</returns>
    Task<bool> IsStaleAsync(ClaimsPrincipal user, CancellationToken cancellationToken);
}
