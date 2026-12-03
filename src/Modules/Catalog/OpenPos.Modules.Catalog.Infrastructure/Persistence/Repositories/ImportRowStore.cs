// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Persistence.Repositories;

/// <summary>Stores the validation rows of import jobs. Inserts use binary COPY inside the transaction of the command (up to 50,000 rows per job).</summary>
internal sealed class ImportRowStore(IDbSession session) : IImportRowStore
{
    public async Task ReplaceAsync(Guid jobId, IReadOnlyList<ImportRowRecord> rows, CancellationToken cancellationToken)
    {
        await DeleteAsync(jobId, cancellationToken);
        if (rows.Count == 0)
        {
            return;
        }

        var connection = (NpgsqlConnection)session.Connection;
        await using var writer = await connection.BeginBinaryImportAsync(
            "COPY catalog.import_job_rows (job_id, row, status, action, sku, \"values\", issues) FROM STDIN (FORMAT BINARY)",
            cancellationToken);
        foreach (var row in rows)
        {
            await writer.StartRowAsync(cancellationToken);
            await writer.WriteAsync(jobId, NpgsqlTypes.NpgsqlDbType.Uuid, cancellationToken);
            await writer.WriteAsync(row.Row, NpgsqlTypes.NpgsqlDbType.Integer, cancellationToken);
            await writer.WriteAsync(row.Status, NpgsqlTypes.NpgsqlDbType.Varchar, cancellationToken);
            await writer.WriteAsync(row.Action, NpgsqlTypes.NpgsqlDbType.Varchar, cancellationToken);
            if (row.Sku is null)
            {
                await writer.WriteNullAsync(cancellationToken);
            }
            else
            {
                await writer.WriteAsync(row.Sku, NpgsqlTypes.NpgsqlDbType.Text, cancellationToken);
            }

            await writer.WriteAsync(row.ValuesJson, NpgsqlTypes.NpgsqlDbType.Jsonb, cancellationToken);
            await writer.WriteAsync(row.IssuesJson, NpgsqlTypes.NpgsqlDbType.Jsonb, cancellationToken);
        }

        await writer.CompleteAsync(cancellationToken);
    }

    public Task DeleteAsync(Guid jobId, CancellationToken cancellationToken) =>
        session.ExecuteAsync("DELETE FROM catalog.import_job_rows WHERE job_id = @jobId", new { jobId }, cancellationToken);

    public async Task<IReadOnlyList<ImportRowDto>> ListAsync(Guid jobId, string? status, int? afterRow, int take, CancellationToken cancellationToken)
    {
        var rows = await session.QueryAsync<DbRow>(
            """
            SELECT row AS Row, status AS Status, action AS Action, sku AS Sku, "values"::text AS Values, issues::text AS Issues
              FROM catalog.import_job_rows
             WHERE job_id = @jobId
               AND (@status::text IS NULL OR status = @status)
               AND (@afterRow::int IS NULL OR row > @afterRow)
             ORDER BY row
             LIMIT @take
            """,
            new { jobId, status, afterRow, take },
            cancellationToken);
        return
        [
            .. rows.Select(row => new ImportRowDto(
                row.Row,
                row.Status,
                row.Action,
                row.Sku,
                ParseValues(row.Values),
                JsonSerializer.Deserialize<List<ImportRowIssueDto>>(row.Issues, ImportRowRecords.Json) ?? [])),
        ];
    }

    private static JsonElement ParseValues(string values)
    {
        using var document = JsonDocument.Parse(values);
        return document.RootElement.Clone();
    }

    private sealed class DbRow
    {
        public int Row { get; set; }

        public string Status { get; set; } = string.Empty;

        public string Action { get; set; } = string.Empty;

        public string? Sku { get; set; }

        public string Values { get; set; } = "{}";

        public string Issues { get; set; } = "[]";
    }
}
