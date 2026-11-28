// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Contracts;

/// <summary>The user created by <see cref="IIdentityProvisioning.CreateInitialAdminAsync" />.</summary>
/// <param name="UserId">The identifier of the new user.</param>
/// <param name="Username">The normalized username.</param>
public sealed record ProvisionedUser(Guid UserId, string Username);
