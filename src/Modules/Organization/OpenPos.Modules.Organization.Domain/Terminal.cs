// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>A paired device. Its identity is the device token; only the SHA-256 hash is stored (CFG-04).</summary>
public sealed class Terminal : AggregateRoot<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private Terminal()
    {
    }

    /// <summary>Gets the register the terminal is paired to.</summary>
    public Guid RegisterId { get; private set; }

    /// <summary>Gets the display name of the device.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the SHA-256 hash of the device token.</summary>
    public string DeviceTokenHash { get; private set; } = string.Empty;

    /// <summary>Gets the platform reported at pairing (<c>unknown</c> when none).</summary>
    public string Platform { get; private set; } = string.Empty;

    /// <summary>Gets the app version reported by the last heartbeat, if any.</summary>
    public string? AppVersion { get; private set; }

    /// <summary>Gets the instant of the last heartbeat.</summary>
    public DateTimeOffset? LastSeenAt { get; private set; }

    /// <summary>Gets the difference in milliseconds between the clock of the device and the server (device minus server) at the last heartbeat that carried the device time.</summary>
    public long? ClockSkewMs { get; private set; }

    /// <summary>Gets how many operations the device had queued offline at the last heartbeat.</summary>
    public int PendingOperations { get; private set; }

    /// <summary>Gets the creation instant of the oldest operation queued on the device at the last heartbeat, if any.</summary>
    public DateTimeOffset? OldestPendingAt { get; private set; }

    /// <summary>Gets whether the device token is still valid.</summary>
    public TerminalStatus Status { get; private set; } = TerminalStatus.Active;

    /// <summary>Gets the instant the terminal was paired.</summary>
    public DateTimeOffset PairedAt { get; private set; }

    /// <summary>Gets the instant the terminal was revoked, if it was.</summary>
    public DateTimeOffset? RevokedAt { get; private set; }

    /// <summary>Gets a value indicating whether the terminal has not been revoked.</summary>
    public bool IsActive => Status == TerminalStatus.Active;

    /// <summary>Pairs a new terminal.</summary>
    /// <param name="registerId">Register the terminal is paired to.</param>
    /// <param name="name">Display name of the device.</param>
    /// <param name="platform">Platform of the device; blank becomes <c>unknown</c>.</param>
    /// <param name="deviceTokenHash">SHA-256 hash of the device token.</param>
    /// <param name="now">Current instant.</param>
    /// <returns>The new active terminal.</returns>
    public static Terminal Pair(Guid registerId, string name, string platform, string deviceTokenHash, DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            RegisterId = registerId,
            Name = name.Trim(),
            Platform = string.IsNullOrWhiteSpace(platform) ? "unknown" : platform.Trim(),
            DeviceTokenHash = deviceTokenHash,
            PairedAt = now,
            LastSeenAt = now,
        };

    /// <summary>Revokes the device token. Idempotent: returns false when the terminal was already revoked.</summary>
    /// <param name="now">Current instant.</param>
    /// <returns>True when the terminal was revoked by this call.</returns>
    public bool Revoke(DateTimeOffset now)
    {
        if (!IsActive)
        {
            return false;
        }

        Status = TerminalStatus.Revoked;
        RevokedAt = now;
        return true;
    }

    /// <summary>Records that the terminal is alive.</summary>
    /// <param name="now">Current instant.</param>
    /// <param name="appVersion">App version reported by the device, if any.</param>
    /// <param name="report">The offline report of the device (clock, queue), if it sent one.</param>
    /// <returns>Success, or UNAUTHENTICATED when the terminal was revoked, or VALIDATION_FAILED when the report is invalid.</returns>
    public Result Heartbeat(DateTimeOffset now, string? appVersion, HeartbeatReport? report = null)
    {
        if (!IsActive)
        {
            return TerminalErrors.Revoked();
        }

        if (report?.PendingOperations is < 0)
        {
            return Error.Validation("pending_operations", "must be zero or greater");
        }

        if (report is not null)
        {
            if (report.ClientTime is { } clientTime)
            {
                ClockSkewMs = (long)(clientTime - now).TotalMilliseconds;
            }

            if (report.PendingOperations is { } pending)
            {
                PendingOperations = pending;
                OldestPendingAt = pending == 0 ? null : report.OldestPendingAt;
            }
            else if (report.OldestPendingAt is { } oldest)
            {
                OldestPendingAt = oldest;
            }
        }

        LastSeenAt = now;
        if (!string.IsNullOrWhiteSpace(appVersion))
        {
            AppVersion = appVersion.Trim();
        }

        return Result.Success();
    }

    /// <summary>Renames the device (CFG-04 RN-9).</summary>
    /// <param name="name">New display name, 1 to 60 characters.</param>
    /// <returns>True when the name changed, false when it was the same; VALIDATION_FAILED when it is blank or too long.</returns>
    public Result<bool> Rename(string? name)
    {
        var trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length is < 1 or > 60)
        {
            return Error.Validation("name", "is required and at most 60 characters");
        }

        if (trimmed == Name)
        {
            return false;
        }

        Name = trimmed;
        return true;
    }
}
