// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Globalization;
using System.Text;
using CsvHelper;
using CsvHelper.Configuration;
using OpenPos.Modules.Catalog.Application.Abstractions;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Catalog.Infrastructure.Services;

/// <summary>CSV reading and writing with CsvHelper: UTF-8 with or without BOM, <c>,</c> or <c>;</c>, quoted fields with line breaks.</summary>
internal sealed class ProductCsvCodec : IProductCsvCodec
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public Result<CsvDocument> Parse(Stream content, char delimiter, bool headerOnly = false)
    {
        string text;
        try
        {
            using var buffer = new MemoryStream();
            content.CopyTo(buffer);
            text = StrictUtf8.GetString(buffer.ToArray());
        }
        catch (DecoderFallbackException)
        {
            return Error.From(ErrorCodes.InvalidEncoding, detail: "The file must be UTF-8 encoded");
        }

        text = text.TrimStart('﻿');
        if (string.IsNullOrWhiteSpace(text))
        {
            return Error.From(ErrorCodes.MissingHeader, detail: "The file is empty; the first row must be the header");
        }

        var parsed = Read(text, delimiter, headerOnly);
        if (parsed is null)
        {
            // The delimiter of the options did not produce a usable header: try the other usual one before giving up.
            parsed = Read(text, delimiter == ',' ? ';' : ',', headerOnly);
        }

        return parsed is null
            ? Error.From(ErrorCodes.MissingHeader, detail: "The first row must be a header containing at least the sku column")
            : parsed;
    }

    public byte[] WriteIssues(IEnumerable<CsvIssue> issues)
    {
        using var stream = new MemoryStream();
        using (var writer = new StreamWriter(stream, new UTF8Encoding(true), leaveOpen: true))
        using (var csv = new CsvWriter(writer, new CsvConfiguration(CultureInfo.InvariantCulture)))
        {
            foreach (var column in new[] { "row", "column", "code", "message", "severity" })
            {
                csv.WriteField(column);
            }

            csv.NextRecord();
            foreach (var issue in issues.OrderBy(i => i.Row))
            {
                csv.WriteField(issue.Row);
                csv.WriteField(issue.Column);
                csv.WriteField(issue.Code);
                csv.WriteField(issue.Message);
                csv.WriteField(issue.IsWarning ? "WARNING" : "ERROR");
                csv.NextRecord();
            }
        }

        return stream.ToArray();
    }

    private static CsvDocument? Read(string text, char delimiter, bool headerOnly)
    {
        var configuration = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            Delimiter = delimiter.ToString(),
            HasHeaderRecord = true,
            BadDataFound = null,
            MissingFieldFound = null,
            HeaderValidated = null,
            IgnoreBlankLines = true,
        };
        using var reader = new StringReader(text);
        using var csv = new CsvReader(reader, configuration);
        if (!csv.Read() || !csv.ReadHeader() || csv.HeaderRecord is not { } record)
        {
            return null;
        }

        var header = record.Select(h => h.Trim().ToLowerInvariant()).ToList();
        if (!header.Contains("sku"))
        {
            return null;
        }

        var rows = new List<CsvRow>();
        while (!headerOnly && csv.Read())
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var i = 0; i < header.Count; i++)
            {
                values[header[i]] = csv.TryGetField<string>(i, out var field) ? field ?? string.Empty : string.Empty;
            }

            rows.Add(new CsvRow(csv.Parser.Row, values));
        }

        return new CsvDocument(header, rows);
    }
}
