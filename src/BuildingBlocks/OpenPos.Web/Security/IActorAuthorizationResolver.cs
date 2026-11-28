// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Security;

/// <summary>Implemented by the Identity module: loads effective permissions (cached by user, branch and perm_version) and checks token freshness.</summary>
public interface IActorAuthorizationResolver
{
    /// <summary>Resolves the permissions and limits of an authenticated principal.</summary>
    /// <param name="principal">The authenticated principal.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The resolution outcome with the actor when resolved.</returns>
    Task<ActorResolution> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken);
}
