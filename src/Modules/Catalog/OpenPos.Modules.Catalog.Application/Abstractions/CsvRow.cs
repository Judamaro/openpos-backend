// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>Parsed CSV (BOM, delimiter and quoting already handled).</summary>
/// <param name="RowNumber">The 1-based row number in the file, header included.</param>
/// <param name="Values">The cells indexed by column name.</param>
public sealed record CsvRow(int RowNumber, IReadOnlyDictionary<string, string> Values);
