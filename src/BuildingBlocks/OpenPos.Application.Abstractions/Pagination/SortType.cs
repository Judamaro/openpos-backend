// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Application.Abstractions.Pagination;

/// <summary>Value type of a sortable column; decides the SQL cast of the keyset parameters and the cursor text format.</summary>
public enum SortType
{
    /// <summary>A <c>text</c> expression.</summary>
    Text,

    /// <summary>A <c>bigint</c> or <c>integer</c> expression.</summary>
    Integer,

    /// <summary>A <c>numeric</c> expression.</summary>
    Decimal,

    /// <summary>A <c>timestamptz</c> expression.</summary>
    Timestamp,

    /// <summary>A <c>uuid</c> expression.</summary>
    Guid,
}
