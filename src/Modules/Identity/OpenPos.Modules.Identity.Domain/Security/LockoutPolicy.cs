// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain.Security;

/// <summary>Progressive lockout arithmetic of SEG-03 and the PIN/IP limits of CFG-03 / SEG-03.</summary>
public static class LockoutPolicy
{
    /// <summary>The longest a progressive lock can last.</summary>
    public static readonly TimeSpan MaxLockDuration = TimeSpan.FromHours(24);

    /// <summary>20 failed password logins from one IP within 15 minutes block that IP for password login.</summary>
    public const int IpFailureThreshold = 20;

    /// <summary>The window in which failed logins of one IP are counted.</summary>
    public static readonly TimeSpan IpWindow = TimeSpan.FromMinutes(15);

    /// <summary>5 failed PINs on a terminal within 5 minutes lock the PIN on that terminal for 5 minutes.</summary>
    public const int PinFailureThreshold = 5;

    /// <summary>The window in which wrong PINs of one terminal are counted.</summary>
    public static readonly TimeSpan PinWindow = TimeSpan.FromMinutes(5);

    /// <summary>How long the PIN stays locked on a terminal.</summary>
    public static readonly TimeSpan PinLockDuration = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Duration of the n-th consecutive lock: the base duration (15 min) doubles with each recurrence, capped at 24 hours.
    /// <paramref name="lockoutCount"/> is 1 for the first lock.
    /// </summary>
    /// <param name="lockoutCount">The ordinal of the lock, 1 for the first.</param>
    /// <param name="baseDuration">The duration of the first lock.</param>
    /// <returns>The lock duration, zero when <paramref name="lockoutCount"/> is below 1.</returns>
    public static TimeSpan LockDuration(int lockoutCount, TimeSpan baseDuration)
    {
        if (lockoutCount < 1)
        {
            return TimeSpan.Zero;
        }

        var shift = Math.Min(lockoutCount - 1, 20);
        var ticks = baseDuration.Ticks * (1L << shift);
        return ticks <= 0 || ticks > MaxLockDuration.Ticks ? MaxLockDuration : TimeSpan.FromTicks(ticks);
    }
}
