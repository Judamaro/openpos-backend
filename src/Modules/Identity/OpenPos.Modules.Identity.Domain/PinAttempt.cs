// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain;

/// <summary>A PIN attempt, counted per terminal (or per acting user when no terminal is involved) for the PIN lockout.</summary>
public sealed class PinAttempt
{
    /// <summary>Required by Entity Framework Core.</summary>
    private PinAttempt()
    {
    }

    /// <summary>Gets the identifier of the attempt.</summary>
    public Guid Id { get; private set; }

    /// <summary><c>t:{terminal id}</c> or <c>u:{acting user id}</c>.</summary>
    public string ScopeKey { get; private set; } = string.Empty;

    /// <summary>Gets the terminal the attempt was made on, or null.</summary>
    public Guid? TerminalId { get; private set; }

    /// <summary>Gets the user whose PIN matched, or null when none did.</summary>
    public Guid? TargetUserId { get; private set; }

    /// <summary>Gets a value indicating whether the attempt succeeded.</summary>
    public bool Succeeded { get; private set; }

    /// <summary>Gets the instant of the attempt.</summary>
    public DateTimeOffset AttemptedAt { get; private set; }

    /// <summary>Builds the scope key that counts the attempts of a terminal.</summary>
    /// <param name="terminalId">The terminal identifier.</param>
    /// <returns>The scope key.</returns>
    public static string ScopeForTerminal(Guid terminalId) => $"t:{terminalId:N}";

    /// <summary>Builds the scope key that counts the attempts of an acting user.</summary>
    /// <param name="userId">The acting user identifier.</param>
    /// <returns>The scope key.</returns>
    public static string ScopeForUser(Guid userId) => $"u:{userId:N}";

    /// <summary>Records an attempt.</summary>
    /// <param name="scopeKey">The scope key the attempt is counted under.</param>
    /// <param name="terminalId">The terminal, or null.</param>
    /// <param name="targetUserId">The user whose PIN matched, or null.</param>
    /// <param name="succeeded">Whether the attempt succeeded.</param>
    /// <param name="now">The instant of the attempt.</param>
    /// <returns>The attempt row.</returns>
    public static PinAttempt Record(string scopeKey, Guid? terminalId, Guid? targetUserId, bool succeeded, DateTimeOffset now) =>
        new() { Id = Guid.CreateVersion7(), ScopeKey = scopeKey, TerminalId = terminalId, TargetUserId = targetUserId, Succeeded = succeeded, AttemptedAt = now };
}
