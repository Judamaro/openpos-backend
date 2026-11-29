// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Jobs;

/// <summary>Daily archive of the audit months that left the retention window (SEG-01 RN-5): compressed, signed, stored as an asset, never deleted.</summary>
/// <param name="archiver">The archiver.</param>
internal sealed class AuditArchiveJob(AuditArchiver archiver) : IScheduledJob
{
    /// <inheritdoc />
    public string Name => "platform.audit-archive";

    /// <inheritdoc />
    public JobSchedule Schedule => JobSchedule.Cron("30 4 * * *");

    /// <inheritdoc />
    public async Task ExecuteAsync(CancellationToken cancellationToken) => await archiver.ArchiveExpiredAsync(cancellationToken);
}
