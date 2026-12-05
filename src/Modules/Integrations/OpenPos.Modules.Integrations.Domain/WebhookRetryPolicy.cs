// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Domain;

/// <summary>The retry schedule of a delivery: 7 attempts (the first and 6 retries) waiting 30 s, 2 min, 10 min, 1 h, 6 h and 24 h, give or take 20 %.</summary>
public static class WebhookRetryPolicy
{
    /// <summary>Attempts a delivery gets before it is dead.</summary>
    public const int MaxAttempts = 7;

    /// <summary>The jitter as a fraction of the delay (plus or minus).</summary>
    public const double JitterFraction = 0.2;

    private static readonly TimeSpan[] Schedule =
    [
        TimeSpan.FromSeconds(30),
        TimeSpan.FromMinutes(2),
        TimeSpan.FromMinutes(10),
        TimeSpan.FromHours(1),
        TimeSpan.FromHours(6),
        TimeSpan.FromHours(24),
    ];

    /// <summary>The nominal wait before the next attempt, without jitter.</summary>
    /// <param name="attemptsMade">Attempts made so far, the failed one included (1 to 6).</param>
    /// <returns>The wait, or null when no attempts are left (the delivery is dead).</returns>
    public static TimeSpan? BaseDelay(int attemptsMade) =>
        attemptsMade >= 1 && attemptsMade < MaxAttempts ? Schedule[attemptsMade - 1] : null;

    /// <summary>The wait before the next attempt with jitter applied.</summary>
    /// <param name="attemptsMade">Attempts made so far, the failed one included.</param>
    /// <param name="unitRandom">A random number in [0, 1): 0.5 means no jitter, 0 the shortest wait and close to 1 the longest.</param>
    /// <returns>The wait, or null when no attempts are left (the delivery is dead).</returns>
    public static TimeSpan? DelayAfterFailure(int attemptsMade, double unitRandom)
    {
        if (BaseDelay(attemptsMade) is not { } baseDelay)
        {
            return null;
        }

        var factor = 1 + (((2 * unitRandom) - 1) * JitterFraction);
        return TimeSpan.FromTicks((long)(baseDelay.Ticks * factor));
    }
}
