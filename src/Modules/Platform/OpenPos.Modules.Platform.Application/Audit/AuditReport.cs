// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Audit;

/// <summary>Builds the tabular form of the audit trail used by the audit export and its export job.</summary>
internal static class AuditReport
{
    /// <summary>Name of the report in <c>export_jobs</c>.</summary>
    public const string Name = "audit";

    /// <summary>Largest number of entries one export reads.</summary>
    public const int MaxRows = 1_000_000;

    /// <summary>Turns audit entries into a report.</summary>
    /// <param name="entries">The entries, oldest first.</param>
    /// <param name="filter">The filters, shown in the report header.</param>
    /// <returns>The report.</returns>
    public static TabularReport Build(IReadOnlyList<AuditEntryDto> entries, AuditFilter filter) => new(
        "Audit trail",
        "audit",
        [
            TabularColumn.Text("id"),
            TabularColumn.Integer("seq"),
            TabularColumn.DateTimeUtc("created_at"),
            TabularColumn.Text("actor_id"),
            TabularColumn.Text("authorized_by"),
            TabularColumn.Text("terminal_id"),
            TabularColumn.Text("branch_id"),
            TabularColumn.Text("ip"),
            TabularColumn.Text("user_agent"),
            TabularColumn.Text("action"),
            TabularColumn.Text("entity_type"),
            TabularColumn.Text("entity_id"),
            TabularColumn.Text("before"),
            TabularColumn.Text("after"),
            TabularColumn.Text("request_id"),
            TabularColumn.Text("prev_hash"),
            TabularColumn.Text("hash"),
        ],
        [.. entries.Select(entry => (IReadOnlyList<object?>)new object?[]
        {
            entry.Id.ToString(),
            entry.Seq,
            entry.CreatedAt,
            entry.ActorId?.ToString(),
            entry.AuthorizedBy?.ToString(),
            entry.TerminalId?.ToString(),
            entry.BranchId?.ToString(),
            entry.Ip,
            entry.UserAgent,
            entry.Action,
            entry.EntityType,
            entry.EntityId,
            entry.Before?.ToJsonString(),
            entry.After?.ToJsonString(),
            entry.RequestId,
            entry.PrevHash,
            entry.Hash,
        })],
        [
            new KeyValuePair<string, string>("Actor", filter.ActorId?.ToString() ?? "all"),
            new KeyValuePair<string, string>("Action", filter.Action ?? "all"),
            new KeyValuePair<string, string>("Entity", $"{filter.EntityType ?? "all"} {filter.EntityId}".Trim()),
            new KeyValuePair<string, string>("From", filter.From?.ToString("O") ?? "start"),
            new KeyValuePair<string, string>("To", filter.To?.ToString("O") ?? "now"),
        ]);
}
