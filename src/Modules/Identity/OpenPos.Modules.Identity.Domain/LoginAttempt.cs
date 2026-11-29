// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain;

/// <summary>A password login attempt (user and IP lockout are computed from these rows, so they work across replicas).</summary>
public sealed class LoginAttempt
{
    /// <summary>Required by Entity Framework Core.</summary>
    private LoginAttempt()
    {
    }

    /// <summary>Gets the identifier of the attempt.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the username that was typed (at most 64 characters).</summary>
    public string Username { get; private set; } = string.Empty;

    /// <summary>Gets the matching user, or null when the username is unknown.</summary>
    public Guid? UserId { get; private set; }

    /// <summary>Gets the IP address the attempt came from.</summary>
    public string Ip { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether the attempt succeeded.</summary>
    public bool Succeeded { get; private set; }

    /// <summary>Gets the instant of the attempt.</summary>
    public DateTimeOffset AttemptedAt { get; private set; }

    /// <summary>Records an attempt.</summary>
    /// <param name="username">The username that was typed.</param>
    /// <param name="userId">The matching user, or null.</param>
    /// <param name="ip">The IP address of the client.</param>
    /// <param name="succeeded">Whether the attempt succeeded.</param>
    /// <param name="now">The instant of the attempt.</param>
    /// <returns>The attempt row.</returns>
    public static LoginAttempt Record(string username, Guid? userId, string ip, bool succeeded, DateTimeOffset now) =>
        new() { Id = Guid.CreateVersion7(), Username = username.Length > 64 ? username[..64] : username, UserId = userId, Ip = ip, Succeeded = succeeded, AttemptedAt = now };
}
