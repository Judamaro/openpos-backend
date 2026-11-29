// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Contracts;

/// <summary>Minimal public view of a user for other modules.</summary>
/// <param name="Id">The user identifier.</param>
/// <param name="Username">The username.</param>
/// <param name="FullName">The full name.</param>
/// <param name="IsActive">Whether the account is not disabled.</param>
public sealed record UserSummary(Guid Id, string Username, string FullName, bool IsActive);
