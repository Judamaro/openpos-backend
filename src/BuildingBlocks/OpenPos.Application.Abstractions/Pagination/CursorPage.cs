// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Application.Abstractions.Pagination;

/// <summary>Cursor-paginated response: <c>{ "data": [...], "next_cursor": "..." }</c> (spec 0.1).</summary>
public sealed record CursorPage<T>(IReadOnlyList<T> Data, string? NextCursor)
{
    public static CursorPage<T> Empty { get; } = new([], null);
}

public static class PageLimits
{
    public const int Default = 50;
    public const int Max = 200;

    public static int Normalize(int? limit) => limit is null or < 1 ? Default : Math.Min(limit.Value, Max);
}
