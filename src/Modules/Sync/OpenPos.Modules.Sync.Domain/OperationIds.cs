// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Domain;

/// <summary>Rules about the operation ids a terminal generates.</summary>
public static class OperationIds
{
    /// <summary>Tells whether a GUID is a version 7 UUID (RFC 9562, variant 10).</summary>
    /// <param name="id">The id.</param>
    /// <returns>True for a UUID v7.</returns>
    public static bool IsUuidV7(Guid id)
    {
        var text = id.ToString("N");
        return id != Guid.Empty && text[12] == '7' && text[16] is '8' or '9' or 'a' or 'b';
    }

    /// <summary>
    /// The 48-bit Unix millisecond timestamp a UUID v7 starts with: the key a batch is processed by. The bits after it are random (.NET does not keep UUID v7 ids
    /// monotonic inside a millisecond), so ids of the same millisecond tie and the position in the request body decides between them.
    /// </summary>
    /// <param name="id">The id, a UUID v7.</param>
    /// <returns>The milliseconds since the Unix epoch.</returns>
    public static long TimestampMs(Guid id) => Convert.ToInt64(id.ToString("N")[..12], 16);
}
