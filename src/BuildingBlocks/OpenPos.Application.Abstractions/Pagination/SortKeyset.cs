// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Application.Abstractions.Pagination;

/// <summary>The keyset condition of a page and its named parameters (<c>@sk0</c>, <c>@sk1</c>, ...).</summary>
/// <param name="Sql">Boolean SQL expression; <c>TRUE</c> when there is no cursor.</param>
/// <param name="Parameters">Parameter values by name (without <c>@</c>), typed per <see cref="SortType"/>.</param>
public sealed record SortKeyset(string Sql, IReadOnlyDictionary<string, object> Parameters)
{
    /// <summary>Gets the condition of a first page: always true, no parameters.</summary>
    public static SortKeyset None { get; } = new("TRUE", new Dictionary<string, object>());

    internal static SortKeyset Build<TRow>(IReadOnlyList<SortKey<TRow>> keys, IReadOnlyList<object> position)
    {
        var parameters = new Dictionary<string, object>();
        var operands = new string[keys.Count];
        for (var index = 0; index < keys.Count; index++)
        {
            parameters["sk" + index.ToString(CultureInfo.InvariantCulture)] = position[index];
            operands[index] = "@sk" + index.ToString(CultureInfo.InvariantCulture) + "::" + SortValues.SqlType(keys[index].Field.Type);
        }

        // The tie-breaker follows the direction of the last user key, so all-same-direction sorts (the common case) use one row comparison.
        if (keys.All(key => key.Descending == keys[0].Descending))
        {
            var columns = string.Join(", ", keys.Select(key => key.Field.Sql));
            return new SortKeyset($"({columns}) {(keys[0].Descending ? "<" : ">")} ({string.Join(", ", operands)})", parameters);
        }

        var alternatives = new List<string>();
        for (var index = 0; index < keys.Count; index++)
        {
            var terms = keys.Take(index).Select((key, previous) => $"{key.Field.Sql} = {operands[previous]}").ToList();
            terms.Add($"{keys[index].Field.Sql} {(keys[index].Descending ? "<" : ">")} {operands[index]}");
            alternatives.Add("(" + string.Join(" AND ", terms) + ")");
        }

        return new SortKeyset("(" + string.Join(" OR ", alternatives) + ")", parameters);
    }
}
