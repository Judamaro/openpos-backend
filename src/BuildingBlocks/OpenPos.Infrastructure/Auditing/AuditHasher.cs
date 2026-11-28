// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Auditing;

/// <summary><c>hash = SHA-256(prev_hash + canonical_json(entry))</c> (spec SEG-01 RN-2).</summary>
internal static class AuditHasher
{
    /// <summary>Drops the sub-microsecond ticks, since PostgreSQL stores timestamps with microsecond precision.</summary>
    /// <param name="utc">A UTC timestamp.</param>
    /// <returns>The same instant truncated to microseconds.</returns>
    public static DateTime TruncateToMicroseconds(DateTime utc) => new(utc.Ticks - (utc.Ticks % 10), DateTimeKind.Utc);

    /// <summary>Serializes the hashed fields as JSON with alphabetically ordered keys and no whitespace.</summary>
    /// <param name="input">The fields of the audit row.</param>
    /// <returns>The canonical JSON text.</returns>
    public static string Canonical(AuditHashInput input)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("action", input.Action);
            WriteString(writer, "actor_id", input.ActorId);
            WriteString(writer, "after", input.After);
            WriteString(writer, "authorized_by", input.AuthorizedBy);
            WriteString(writer, "before", input.Before);
            WriteString(writer, "branch_id", input.BranchId);
            writer.WriteString("created_at", input.CreatedAtUtc.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", System.Globalization.CultureInfo.InvariantCulture));
            WriteString(writer, "entity_id", input.EntityId);
            WriteString(writer, "entity_type", input.EntityType);
            writer.WriteString("id", input.Id);
            WriteString(writer, "ip", input.Ip);
            WriteString(writer, "request_id", input.RequestId);
            WriteString(writer, "terminal_id", input.TerminalId);
            WriteString(writer, "user_agent", input.UserAgent);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Chains a row to its predecessor.</summary>
    /// <param name="previousHash">Hash of the previous row, empty for the first one.</param>
    /// <param name="canonicalJson">Canonical JSON of the current row.</param>
    /// <returns>Lowercase hexadecimal SHA-256.</returns>
    public static string ComputeHash(string previousHash, string canonicalJson) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(previousHash + canonicalJson)));

    private static void WriteString(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is null)
        {
            writer.WriteNull(name);
        }
        else
        {
            writer.WriteString(name, value);
        }
    }

    private static void WriteString(Utf8JsonWriter writer, string name, Guid? value)
    {
        if (value is null)
        {
            writer.WriteNull(name);
        }
        else
        {
            writer.WriteString(name, value.Value);
        }
    }
}
