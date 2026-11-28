// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Security;

/// <summary>Result of <see cref="IActorAuthorizationResolver.ResolveAsync"/>.</summary>
/// <param name="Status">The resolution outcome.</param>
/// <param name="Actor">The resolved actor; set only when <paramref name="Status"/> is <see cref="ActorResolutionStatus.Resolved"/>.</param>
public sealed record ActorResolution(ActorResolutionStatus Status, ResolvedActor? Actor = null);
