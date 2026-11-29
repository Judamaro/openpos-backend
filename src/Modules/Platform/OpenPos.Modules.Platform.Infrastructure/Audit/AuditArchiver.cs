// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Audit;

/// <summary>
/// Retention of the audit trail (SEG-01 RN-5): a monthly partition that ended more than <see cref="AuditOptions.RetentionYears"/> years ago is written as
/// gzip-compressed JSON lines, signed with HMAC-SHA256 and stored in the asset store; <c>platform.audit_archives</c> records it. <b>Nothing is deleted</b>:
/// dropping partitions would break the hash chain from the start of the trail, so it is left to an explicit, audited operator decision (documented in ADR 0009).
/// </summary>
/// <param name="dataSource">Source of the read connection.</param>
/// <param name="assets">The asset store.</param>
/// <param name="context">The platform context.</param>
/// <param name="unitOfWork">Transactions.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="clock">The clock.</param>
/// <param name="options">The audit options.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class AuditArchiver(
    NpgsqlDataSource dataSource,
    IAssetStore assets,
    PlatformDbContext context,
    IUnitOfWork unitOfWork,
    IAuditLog audit,
    IClock clock,
    IOptions<AuditOptions> options,
    ILogger<AuditArchiver> logger)
{
    /// <summary>Archives every expired month that is not archived yet.</summary>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The number of archives made.</returns>
    public async Task<int> ArchiveExpiredAsync(CancellationToken cancellationToken)
    {
        var key = options.Value.SigningKeyBytes();
        if (key is null)
        {
            logger.LogWarning("Audit:ArchiveSigningKey is missing or shorter than 32 characters: audit partitions are not archived");
            return 0;
        }

        var cutoff = clock.UtcNow.AddYears(-options.Value.RetentionYears);
        var archived = await context.AuditArchives.Select(archive => archive.Partition).ToListAsync(cancellationToken);
        var created = 0;
        foreach (var partition in await ListPartitionsAsync(cancellationToken))
        {
            var (name, from, to) = partition;
            if (to > cutoff || archived.Contains(name))
            {
                continue;
            }

            if (await ArchiveAsync(name, from, to, key, cancellationToken))
            {
                created++;
            }
        }

        return created;
    }

    [GeneratedRegex(@"^audit_log_(\d{4})_(\d{2})$")]
    private static partial Regex PartitionName();

    private async Task<List<(string Name, DateTimeOffset From, DateTimeOffset To)>> ListPartitionsAsync(CancellationToken cancellationToken)
    {
        var partitions = new List<(string, DateTimeOffset, DateTimeOffset)>();
        await using var command = dataSource.CreateCommand(
            """
            SELECT c.relname FROM pg_inherits i
              JOIN pg_class c ON c.oid = i.inhrelid
              JOIN pg_class p ON p.oid = i.inhparent
              JOIN pg_namespace n ON n.oid = p.relnamespace
             WHERE n.nspname = 'platform' AND p.relname = 'audit_log'
             ORDER BY c.relname
            """);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var match = PartitionName().Match(reader.GetString(0));
            if (match.Success)
            {
                var from = new DateTimeOffset(int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture), 1, 0, 0, 0, TimeSpan.Zero);
                partitions.Add((match.Value, from, from.AddMonths(1)));
            }
        }

        return partitions;
    }

    private async Task<bool> ArchiveAsync(string partition, DateTimeOffset from, DateTimeOffset to, byte[] key, CancellationToken cancellationToken)
    {
        long rows = 0;
        using var compressed = new MemoryStream();
        await using (var gzip = new GZipStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        await using (var writer = new StreamWriter(gzip, new UTF8Encoding(false)))
        {
            // The partition name was matched against a strict pattern, so it is safe to put in the statement.
            await using var command = dataSource.CreateCommand($"SELECT to_json(t)::text FROM platform.\"{partition}\" t ORDER BY seq");
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                await writer.WriteLineAsync(reader.GetString(0).AsMemory(), cancellationToken);
                rows++;
            }
        }

        if (rows == 0)
        {
            return false;
        }

        var bytes = compressed.ToArray();
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var signature = AuditArchiveSignature.Sign(key, bytes);
        await using var scope = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
        var asset = await assets.SaveAsync(bytes, "application/gzip", cancellationToken);
        context.AuditArchives.Add(AuditArchive.Create(Guid.CreateVersion7(), partition, from, to, rows, asset.Id, sha256, signature, clock.UtcNow));
        await context.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry("audit.archive.created", "audit_archive", partition, After: new { partition, rows, sha256, signature, asset_id = asset.Id }),
            cancellationToken);
        await scope.CommitAsync(cancellationToken);
        logger.LogInformation("Archived audit partition {Partition}: {Rows} entries", partition, rows);
        return true;
    }
}
