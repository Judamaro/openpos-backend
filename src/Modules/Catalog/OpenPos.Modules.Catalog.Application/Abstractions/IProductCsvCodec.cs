// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>Reads and writes the product CSV format (CAT-03).</summary>
public interface IProductCsvCodec
{
    /// <summary>Parses a CSV file. Fails with INVALID_ENCODING (not UTF-8) or MISSING_HEADER (no <c>sku</c> column).</summary>
    /// <param name="content">The file content.</param>
    /// <param name="delimiter">The delimiter.</param>
    /// <param name="headerOnly">True to read only the header (the rows are left empty).</param>
    /// <returns>The document, or the error.</returns>
    Result<CsvDocument> Parse(Stream content, char delimiter, bool headerOnly = false);

    /// <summary>Writes the error report of an import.</summary>
    /// <param name="issues">The issues.</param>
    /// <returns>The CSV bytes.</returns>
    byte[] WriteIssues(IEnumerable<CsvIssue> issues);
}
