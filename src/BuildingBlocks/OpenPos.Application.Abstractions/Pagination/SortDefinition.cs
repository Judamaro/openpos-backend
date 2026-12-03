// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Application.Abstractions.Pagination;

/// <summary>
/// The sorts one list endpoint accepts: a whitelist of fields, a default sort and a tie-breaker (spec 0.1, <c>?sort=-created_at</c>).
/// </summary>
/// <remarks>
/// <para>
/// <c>sort</c> is a comma-separated list of at most <see cref="MaxKeys"/> fields; a leading <c>-</c> means descending. A field can appear once.
/// The tie-breaker (a unique column, normally <c>id</c>) is always the last key: it is appended in the direction of the last key, or the client
/// can name it explicitly as the last key. Without <c>sort</c> the endpoint's default sort applies, so existing behaviour does not change.
/// </para>
/// <para>
/// Sortable columns must be NOT NULL: the keyset comparison does not handle NULLs, so nullable columns are not offered (or are wrapped
/// in <c>COALESCE</c> by the endpoint). A cursor carries the normalised sort and the key values of the last row; a cursor issued under another
/// sort, or one that cannot be decoded, is a <c>VALIDATION_FAILED</c> on <c>cursor</c> with code <c>invalid_cursor</c>.
/// </para>
/// </remarks>
/// <typeparam name="TRow">Row type the cursor values are read from.</typeparam>
public sealed class SortDefinition<TRow>
{
    /// <summary>Largest number of keys a client can send, the tie-breaker included.</summary>
    public const int MaxKeys = 2;

    private readonly Dictionary<string, SortField<TRow>> fields;
    private readonly SortField<TRow> tieBreaker;
    private readonly string defaultSort;

    /// <summary>Initializes a new instance of the <see cref="SortDefinition{TRow}"/> class.</summary>
    /// <param name="fields">Fields the client can sort by (the tie-breaker is accepted too and need not be listed).</param>
    /// <param name="tieBreaker">Unique column appended as the last key.</param>
    /// <param name="defaultSort">Sort used when the client sends none, in the same syntax as <c>sort</c>.</param>
    public SortDefinition(IReadOnlyList<SortField<TRow>> fields, SortField<TRow> tieBreaker, string defaultSort)
    {
        this.fields = fields.ToDictionary(field => field.Name, StringComparer.OrdinalIgnoreCase);
        this.fields[tieBreaker.Name] = tieBreaker;
        this.tieBreaker = tieBreaker;
        this.defaultSort = defaultSort;
        AllowedFields = [.. this.fields.Keys];
    }

    /// <summary>Gets the field names a client can use, for documentation and error messages.</summary>
    public IReadOnlyList<string> AllowedFields { get; }

    /// <summary>Gets the description to put on the OpenAPI <c>sort</c> parameter.</summary>
    public string Description =>
        $"Comma-separated sort fields, at most {MaxKeys}; prefix a field with - for descending. Allowed: {string.Join(", ", AllowedFields)}. Default: {defaultSort}.";

    /// <summary>Validates the sort and the cursor of a request.</summary>
    /// <param name="sort">The <c>sort</c> query value, or null for the default.</param>
    /// <param name="cursor">The <c>cursor</c> query value, or null for the first page.</param>
    /// <returns>The plan, or <c>VALIDATION_FAILED</c> on <c>sort</c> (<c>invalid_sort</c>) or on <c>cursor</c> (<c>invalid_cursor</c>).</returns>
    public Result<SortPlan<TRow>> Prepare(string? sort, string? cursor)
    {
        var keys = ParseKeys(string.IsNullOrWhiteSpace(sort) ? defaultSort : sort, out var failure);
        if (keys is null)
        {
            return Error.Validation([new FieldError("sort", "invalid_sort", failure!)], $"Allowed sort fields: {string.Join(", ", AllowedFields)}. Prefix a field with - for descending; at most {MaxKeys} fields.");
        }

        if (string.IsNullOrWhiteSpace(cursor))
        {
            return new SortPlan<TRow>(keys, null);
        }

        var signature = string.Join(',', keys.Select(key => (key.Descending ? "-" : string.Empty) + key.Field.Name));
        if (!CursorCodec.TryDecode<SortCursor>(cursor, out var payload) || payload.Sort != signature || payload.Values is not { } values || values.Length != keys.Count)
        {
            return Error.Validation("cursor", "is not valid for this list and sort", "invalid_cursor");
        }

        var position = new List<object>(keys.Count);
        for (var index = 0; index < keys.Count; index++)
        {
            if (!SortValues.TryParse(keys[index].Field.Type, values[index], out var value))
            {
                return Error.Validation("cursor", "is not valid for this list and sort", "invalid_cursor");
            }

            position.Add(value);
        }

        return new SortPlan<TRow>(keys, position);
    }

    private List<SortKey<TRow>>? ParseKeys(string sort, out string? failure)
    {
        failure = null;
        var tokens = sort.Split(',', StringSplitOptions.TrimEntries);
        if (tokens.Length > MaxKeys)
        {
            failure = $"accepts at most {MaxKeys} fields; allowed: {Allowed()}";
            return null;
        }

        var keys = new List<SortKey<TRow>>(tokens.Length + 1);
        foreach (var token in tokens)
        {
            var descending = token.StartsWith('-');
            var name = token.TrimStart('-', '+');
            if (!fields.TryGetValue(name, out var field))
            {
                failure = $"unknown sort field '{token}'; allowed: {Allowed()}";
                return null;
            }

            if (keys.Any(key => key.Field == field))
            {
                failure = $"sort field '{field.Name}' is repeated";
                return null;
            }

            keys.Add(new SortKey<TRow>(field, descending));
        }

        if (keys.Take(keys.Count - 1).Any(key => key.Field == tieBreaker))
        {
            failure = $"'{tieBreaker.Name}' is unique and must be the last sort field";
            return null;
        }

        if (keys[^1].Field != tieBreaker)
        {
            keys.Add(new SortKey<TRow>(tieBreaker, keys[^1].Descending));
        }

        return keys;
    }

    private string Allowed() => string.Join(", ", AllowedFields) + " (prefix - for descending)";
}
