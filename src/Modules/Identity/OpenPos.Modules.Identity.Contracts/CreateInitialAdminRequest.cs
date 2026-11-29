// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Contracts;

/// <summary>Data of the first administrator created by the setup wizard.</summary>
/// <param name="Username">The username of the administrator.</param>
/// <param name="FullName">The full name of the administrator.</param>
/// <param name="Email">The email address, or null.</param>
/// <param name="Password">The initial password; the password policy applies.</param>
/// <param name="Pin">The optional PIN; the PIN policy applies.</param>
/// <param name="BusinessNames">Legal and trade name of the business: a password containing any of them is rejected (SEG-03).</param>
public sealed record CreateInitialAdminRequest(
    string Username,
    string FullName,
    string? Email,
    string Password,
    string? Pin,
    IReadOnlyList<string> BusinessNames);
