// SPDX-License-Identifier: AGPL-3.0-or-later
using Npgsql;
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Persistence;

namespace OpenPos.Infrastructure.Auditing;

/// <summary>Walks <c>platform.audit_log</c> in chain order recomputing every hash and reports the first broken link.</summary>
internal sealed class AuditChainVerifier(NpgsqlDataSource dataSource) : IAuditChainVerifier
{
    public async Task<AuditChainVerification> VerifyAsync(DateTimeOffset? from = null, DateTimeOffset? to = null, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);

        var expectedPrevious = string.Empty;
        if (from is not null)
        {
            await using var head = new NpgsqlCommand(
                "SELECT hash FROM platform.audit_log WHERE created_at < @from ORDER BY seq DESC LIMIT 1", connection);
            head.Parameters.AddWithValue("from", from.Value.UtcDateTime);
            expectedPrevious = await head.ExecuteScalarAsync(cancellationToken) as string ?? string.Empty;
        }

        await using var command = new NpgsqlCommand(
            """
            SELECT id, seq, created_at, actor_id, authorized_by, terminal_id, branch_id, ip, user_agent, action,
                   entity_type, entity_id, before::text, after::text, request_id, prev_hash, hash
            FROM platform.audit_log
            WHERE (@from::timestamptz IS NULL OR created_at >= @from)
              AND (@to::timestamptz IS NULL OR created_at <= @to)
            ORDER BY seq
            """,
            connection);
        command.Parameters.AddWithValue("from", NpgsqlTypes.NpgsqlDbType.TimestampTz, (object?)from?.UtcDateTime ?? DBNull.Value);
        command.Parameters.AddWithValue("to", NpgsqlTypes.NpgsqlDbType.TimestampTz, (object?)to?.UtcDateTime ?? DBNull.Value);

        long checkedCount = 0;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var id = reader.GetGuid(0);
            var seq = reader.GetInt64(1);
            var input = new AuditHashInput(
                id,
                reader.GetDateTime(2),
                Guid(reader, 3),
                Guid(reader, 4),
                Guid(reader, 5),
                Guid(reader, 6),
                Text(reader, 7),
                Text(reader, 8),
                reader.GetString(9),
                Text(reader, 10),
                Text(reader, 11),
                Text(reader, 12),
                Text(reader, 13),
                Text(reader, 14));
            var storedPrevious = reader.GetString(15);
            var storedHash = reader.GetString(16);

            var recomputed = AuditHasher.ComputeHash(storedPrevious, AuditHasher.Canonical(input));
            checkedCount++;
            if (!string.Equals(storedPrevious, expectedPrevious, StringComparison.Ordinal)
                || !string.Equals(recomputed, storedHash, StringComparison.Ordinal))
            {
                return new AuditChainVerification(false, id, seq, checkedCount);
            }

            expectedPrevious = storedHash;
        }

        return new AuditChainVerification(true, null, null, checkedCount);
    }

    private static Guid? Guid(NpgsqlDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetGuid(ordinal);

    private static string? Text(NpgsqlDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
}
