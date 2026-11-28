// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Security;

/// <summary>Permissions and limits of the authenticated actor, resolved from the database for the current request.</summary>
/// <param name="Username">The user name, when the actor is a user.</param>
/// <param name="Permissions">The effective permission codes.</param>
/// <param name="Limits">The monetary limits of the actor's roles.</param>
/// <param name="IsServiceAccount">Whether the actor is a service account (API key).</param>
/// <param name="MustChangePassword">Whether the user still has to change a reset password.</param>
public sealed record ResolvedActor(
    string? Username,
    IReadOnlySet<string> Permissions,
    RoleLimits Limits,
    bool IsServiceAccount,
    bool MustChangePassword);
