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

    /// <summary>The order in which a batch is processed: the canonical text of the id, so that UUID v7 ids sort by creation time.</summary>
    /// <param name="id">The id.</param>
    /// <returns>The key to sort by, with ordinal comparison.</returns>
    public static string SortKey(Guid id) => id.ToString("D");
}
