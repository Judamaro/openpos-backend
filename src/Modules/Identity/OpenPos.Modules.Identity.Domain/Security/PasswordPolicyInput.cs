// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain.Security;

/// <summary>Everything the password policy needs to judge a password (SEG-03 RN-1).</summary>
/// <param name="Password">The candidate password.</param>
/// <param name="Username">The username that must not appear in the password, or null.</param>
/// <param name="BusinessNames">The business names that must not appear in the password.</param>
/// <param name="MinLength">The minimum length configured by the administrator.</param>
/// <param name="IsCompromised">Tells whether a password is in the compromised list.</param>
public sealed record PasswordPolicyInput(
    string Password,
    string? Username,
    IReadOnlyCollection<string> BusinessNames,
    int MinLength,
    Func<string, bool> IsCompromised);
