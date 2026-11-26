// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace OpenPos.Infrastructure.Auditing;

/// <summary>The fields that participate in the hash of an audit row. Timestamps are microsecond-truncated UTC (PostgreSQL precision).</summary>
internal sealed record AuditHashInput(
    Guid Id,
    DateTime CreatedAtUtc,
    Guid? ActorId,
    Guid? AuthorizedBy,
    Guid? TerminalId,
    Guid? BranchId,
    string? Ip,
    string? UserAgent,
    string Action,
    string? EntityType,
    string? EntityId,
    string? Before,
    string? After,
    string? RequestId);

/// <summary><c>hash = SHA-256(prev_hash + canonical_json(entry))</c> (spec SEG-01 RN-2).</summary>
internal static class AuditHasher
{
    public static DateTime TruncateToMicroseconds(DateTime utc) => new(utc.Ticks - (utc.Ticks % 10), DateTimeKind.Utc);

    public static string Canonical(AuditHashInput e)
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream))
        {
            w.WriteStartObject();
            w.WriteString("action", e.Action);
            WriteString(w, "actor_id", e.ActorId);
            WriteString(w, "after", e.After);
            WriteString(w, "authorized_by", e.AuthorizedBy);
            WriteString(w, "before", e.Before);
            WriteString(w, "branch_id", e.BranchId);
            w.WriteString("created_at", e.CreatedAtUtc.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", System.Globalization.CultureInfo.InvariantCulture));
            WriteString(w, "entity_id", e.EntityId);
            WriteString(w, "entity_type", e.EntityType);
            w.WriteString("id", e.Id);
            WriteString(w, "ip", e.Ip);
            WriteString(w, "request_id", e.RequestId);
            WriteString(w, "terminal_id", e.TerminalId);
            WriteString(w, "user_agent", e.UserAgent);
            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static string ComputeHash(string previousHash, string canonicalJson) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(previousHash + canonicalJson)));

    private static void WriteString(Utf8JsonWriter w, string name, string? value)
    {
        if (value is null)
        {
            w.WriteNull(name);
        }
        else
        {
            w.WriteString(name, value);
        }
    }

    private static void WriteString(Utf8JsonWriter w, string name, Guid? value)
    {
        if (value is null)
        {
            w.WriteNull(name);
        }
        else
        {
            w.WriteString(name, value.Value);
        }
    }
}
