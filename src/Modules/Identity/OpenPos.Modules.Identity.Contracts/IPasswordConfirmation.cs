// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Contracts;

/// <summary>Re-checks the password of a user before a dangerous action (for example restoring a backup, SEG-02 RN-5).</summary>
public interface IPasswordConfirmation
{
    /// <summary>Verifies the password of an interactive user. Service accounts, disabled users and unknown users never match.</summary>
    /// <param name="userId">The user.</param>
    /// <param name="password">The plain-text password typed by the user.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>True when the password is right.</returns>
    Task<bool> VerifyAsync(Guid userId, string password, CancellationToken cancellationToken = default);
}
