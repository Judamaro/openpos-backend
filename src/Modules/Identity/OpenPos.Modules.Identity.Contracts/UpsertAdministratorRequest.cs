// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Contracts;

/// <summary>Data of the administrator that <c>pos import-full</c> creates (or takes over) in the installation that received the data.</summary>
/// <param name="Username">The username (normalized by the module).</param>
/// <param name="Password">The password; the password policy applies.</param>
public sealed record UpsertAdministratorRequest(string Username, string Password);
