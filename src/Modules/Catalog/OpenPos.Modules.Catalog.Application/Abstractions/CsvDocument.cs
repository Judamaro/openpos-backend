// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>A parsed CSV file.</summary>
/// <param name="Header">The column names.</param>
/// <param name="Rows">The data rows.</param>
public sealed record CsvDocument(IReadOnlyList<string> Header, IReadOnlyList<CsvRow> Rows);
