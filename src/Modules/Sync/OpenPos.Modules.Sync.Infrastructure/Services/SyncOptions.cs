// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Services;

/// <summary>Options of the Sync module, bound from the <c>Sync</c> configuration section.</summary>
public sealed class SyncOptions
{
    /// <summary>Name of the configuration section.</summary>
    public const string Section = "Sync";

    /// <summary>
    /// Gets or sets the ECDSA P-256 private key (PEM) that signs the offline bundles. It lives outside the database. A <c>\n</c> written as two characters
    /// (as environment files do) is read as a line break. Generate one with: <c>openssl ecparam -name prime256v1 -genkey -noout | openssl pkcs8 -topk8 -nocrypt</c>.
    /// </summary>
    public string? BundleSigningKey { get; set; }

    /// <summary>
    /// Gets or sets the safety margin, in seconds, subtracted from the pull watermark. The watermark is the earlier of the instant of the pull and the start of the oldest
    /// transaction in flight that holds a transaction id (read from <c>pg_stat_activity</c>), so a row stamped inside a transaction that has not committed yet is never
    /// passed by a cursor. The margin only covers the clock skew between the application, which stamps <c>updated_at</c>, and the database, which dates the transactions,
    /// and the writers the role of the application cannot see (sessions of another role). It is not what makes the pull safe. Default 5.
    /// </summary>
    public int PullSafetyLagSeconds { get; set; } = 5;

    /// <summary>
    /// Gets or sets how many <c>POST /sync/push</c> requests one instance processes at the same time. Each running push holds one connection for its lock and one more
    /// for the operation in flight, so keep twice this value well below the Npgsql <c>Maximum Pool Size</c> (100 by default). Default 16.
    /// </summary>
    public int MaxConcurrentPushes { get; set; } = 16;

    /// <summary>Gets or sets the seconds a push waits for a free slot before it answers <c>503 SYNC_BUSY</c> with <c>Retry-After</c>. Default 10.</summary>
    public int PushQueueTimeoutSeconds { get; set; } = 10;

    /// <summary>Gets or sets the seconds a push waits for the lock of its terminal (another push of the same terminal, maybe on another instance) before it answers <c>503 SYNC_BUSY</c>. Default 30.</summary>
    public int BatchLockTimeoutSeconds { get; set; } = 30;

    /// <summary>Normalizes the configured PEM.</summary>
    /// <param name="value">The configured text.</param>
    /// <returns>The PEM with real line breaks, or null when nothing is configured.</returns>
    public static string? NormalizePem(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : (value.Contains('\n', StringComparison.Ordinal) ? value : value.Replace("\\n", "\n", StringComparison.Ordinal)).Trim() + "\n";
}
