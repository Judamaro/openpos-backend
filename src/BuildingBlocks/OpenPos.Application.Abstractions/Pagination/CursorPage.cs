// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Application.Abstractions.Pagination;

/// <summary>Cursor-paginated response: <c>{ "data": [...], "next_cursor": "..." }</c> (spec 0.1).</summary>
/// <typeparam name="T">Item type.</typeparam>
/// <param name="Data">Items of the page.</param>
/// <param name="NextCursor">Cursor of the next page, or null on the last page.</param>
public sealed record CursorPage<T>(IReadOnlyList<T> Data, string? NextCursor)
{
    /// <summary>Gets an empty last page.</summary>
    public static CursorPage<T> Empty { get; } = new([], null);
}

/// <summary>Page size limits shared by every list endpoint.</summary>
public static class PageLimits
{
    /// <summary>Page size used when the client sends none.</summary>
    public const int Default = 50;

    /// <summary>Largest page size accepted.</summary>
    public const int Max = 200;

    /// <summary>Applies the default and the maximum to a requested page size.</summary>
    /// <param name="limit">Requested page size, if any.</param>
    /// <returns>The effective page size.</returns>
    public static int Normalize(int? limit) => limit is null or < 1 ? Default : Math.Min(limit.Value, Max);
}
