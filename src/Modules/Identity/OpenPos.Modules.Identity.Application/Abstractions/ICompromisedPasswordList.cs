// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Abstractions;

/// <summary>Local list of compromised passwords (embedded resource, SEG-03 RN-1).</summary>
public interface ICompromisedPasswordList
{
    /// <summary>Checks whether a password is in the list.</summary>
    /// <param name="password">The candidate password.</param>
    /// <returns>True when it is a known compromised password.</returns>
    bool Contains(string password);
}
