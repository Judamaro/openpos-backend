// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>Single-use pairing code of a register: 8 characters, 10 minutes, stored hashed (CFG-04).</summary>
public sealed class TerminalPairingCode
{
    /// <summary>How long a pairing code stays valid.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    /// <summary>Required by Entity Framework Core.</summary>
    private TerminalPairingCode()
    {
    }

    /// <summary>Gets the hash of the code (primary key).</summary>
    public string CodeHash { get; private set; } = string.Empty;

    /// <summary>Gets the register the code pairs a terminal to.</summary>
    public Guid RegisterId { get; private set; }

    /// <summary>Gets the instant the code expires.</summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>Gets the instant the code was used, if it was.</summary>
    public DateTimeOffset? UsedAt { get; private set; }

    /// <summary>Gets the user that issued the code, if known.</summary>
    public Guid? CreatedBy { get; private set; }

    /// <summary>Gets the instant the code was issued.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Issues a code valid for <see cref="Lifetime"/>.</summary>
    /// <param name="codeHash">Hash of the plain code.</param>
    /// <param name="registerId">Register to pair.</param>
    /// <param name="now">Current instant.</param>
    /// <param name="createdBy">User that issues the code.</param>
    /// <returns>The new, unused code.</returns>
    public static TerminalPairingCode Issue(string codeHash, Guid registerId, DateTimeOffset now, Guid? createdBy) =>
        new() { CodeHash = codeHash, RegisterId = registerId, CreatedAt = now, ExpiresAt = now + Lifetime, CreatedBy = createdBy };
}
