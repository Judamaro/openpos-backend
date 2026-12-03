// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Application.Abstractions.Pagination;

/// <summary>A column a list endpoint can be sorted by. The column must be <c>NOT NULL</c> (or wrapped so the expression never yields null): keyset comparison does not handle NULLs.</summary>
/// <typeparam name="TRow">Row type the cursor values are read from.</typeparam>
/// <param name="Name">API field name (snake_case), as the client sends it in <c>sort</c>.</param>
/// <param name="Sql">SQL expression of the column, used in <c>ORDER BY</c> and in the keyset comparison.</param>
/// <param name="Type">Value type of the expression.</param>
/// <param name="Value">Reads the value of the field from a row; must return a non-null value of the matching CLR type.</param>
public sealed record SortField<TRow>(string Name, string Sql, SortType Type, Func<TRow, object> Value);
