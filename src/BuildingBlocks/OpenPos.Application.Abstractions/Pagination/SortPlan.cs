// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Application.Abstractions.Pagination;

/// <summary>
/// A validated sort and cursor, ready to be put in a query: the <c>ORDER BY</c> list, the keyset condition and the cursor encoder.
/// Built by <see cref="SortDefinition{TRow}.Prepare"/>.
/// </summary>
/// <typeparam name="TRow">Row type the cursor values are read from.</typeparam>
public sealed class SortPlan<TRow>
{
    private readonly IReadOnlyList<SortKey<TRow>> keys;

    internal SortPlan(IReadOnlyList<SortKey<TRow>> keys, IReadOnlyList<object>? after)
    {
        this.keys = keys;
        After = after;
        Signature = string.Join(',', keys.Select(key => (key.Descending ? "-" : string.Empty) + key.Field.Name));
        OrderBy = string.Join(", ", keys.Select(key => key.Field.Sql + (key.Descending ? " DESC" : " ASC")));
        Keyset = KeysetFor(after);
    }

    /// <summary>Gets the normalised sort, tie-breaker included (for example <c>-completed_at,-id</c>); it is the signature stored in the cursor.</summary>
    public string Signature { get; }

    /// <summary>Gets the SQL <c>ORDER BY</c> list, without the keywords (for example <c>s.completed_at DESC, s.id DESC</c>).</summary>
    public string OrderBy { get; }

    /// <summary>Gets the position decoded from the request cursor, or null on the first page.</summary>
    public IReadOnlyList<object>? After { get; }

    /// <summary>Gets the keyset condition for <see cref="After"/> (<c>TRUE</c> on the first page), to be joined with <c>AND</c>; its parameters are in <see cref="SortKeyset.Parameters"/>.</summary>
    public SortKeyset Keyset { get; }

    /// <summary>Builds the keyset condition that selects the rows after a position (used to resume a scan from the last row read).</summary>
    /// <param name="position">Key values of the last row already read, or null for no restriction.</param>
    /// <returns>The condition and its parameters.</returns>
    public SortKeyset KeysetFor(IReadOnlyList<object>? position) => position is null ? SortKeyset.None : SortKeyset.Build(keys, position);

    /// <summary>Reads the key values of a row, in sort order.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The position of the row.</returns>
    public IReadOnlyList<object> PositionOf(TRow row) => [.. keys.Select(key => key.Field.Value(row))];

    /// <summary>Encodes the position of a row as the cursor of the next page.</summary>
    /// <param name="row">Last row of the page.</param>
    /// <returns>The opaque cursor.</returns>
    public string EncodeCursor(TRow row) => EncodeCursor(PositionOf(row));

    /// <summary>Encodes a position as a cursor.</summary>
    /// <param name="position">Key values, in sort order.</param>
    /// <returns>The opaque cursor.</returns>
    public string EncodeCursor(IReadOnlyList<object> position) =>
        CursorCodec.Encode(new SortCursor(Signature, [.. keys.Select((key, index) => SortValues.Format(key.Field.Type, position[index]))]));
}

/// <summary>Cursor payload of a sorted list: the sort it was issued under and the key values of the last row, as text.</summary>
/// <param name="Sort">Normalised sort signature.</param>
/// <param name="Values">Key values of the last row, in sort order, formatted by type.</param>
internal sealed record SortCursor(string Sort, string[] Values);

/// <summary>A sort key: a field and its direction.</summary>
/// <typeparam name="TRow">Row type.</typeparam>
/// <param name="Field">The field.</param>
/// <param name="Descending">True for descending order.</param>
internal sealed record SortKey<TRow>(SortField<TRow> Field, bool Descending);
