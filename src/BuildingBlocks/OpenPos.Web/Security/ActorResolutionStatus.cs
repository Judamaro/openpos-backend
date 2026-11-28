// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Security;

/// <summary>Outcome of resolving the actor of an authenticated request.</summary>
public enum ActorResolutionStatus
{
    /// <summary>The actor was resolved.</summary>
    Resolved,

    /// <summary>The token's <c>perm_version</c> is older than the user's (401 TOKEN_STALE).</summary>
    Stale,

    /// <summary>The user, session or API key no longer exists or was revoked (401 UNAUTHENTICATED).</summary>
    Invalid,
}
