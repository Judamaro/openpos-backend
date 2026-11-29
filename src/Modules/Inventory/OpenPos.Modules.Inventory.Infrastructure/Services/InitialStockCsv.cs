// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Services;

/// <summary>Reads the initial-stock CSV (<c>sku,quantity,unit_cost</c>; UTF-8, comma or semicolon). Quantities and costs use a decimal point.</summary>
internal static class InitialStockCsv
{
    /// <summary>Parses the file into rows, or reports why it cannot be read.</summary>
    /// <param name="bytes">Content of the uploaded file.</param>
    /// <returns>The rows, or INVALID_ENCODING, MISSING_HEADER, LINE_LIMIT_EXCEEDED or VALIDATION_FAILED.</returns>
    public static Result<IReadOnlyList<InitialStockRow>> Parse(byte[] bytes)
    {
        string text;
        try
        {
            text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (ArgumentException)
        {
            return StockImportErrors.InvalidEncoding();
        }

        text = text.TrimStart('﻿');
        var firstLine = text.Split('\n', 2)[0];
        var delimiter = firstLine.Contains(';', StringComparison.Ordinal) && !firstLine.Contains(',', StringComparison.Ordinal) ? ";" : ",";

        var configuration = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            Delimiter = delimiter,
            HasHeaderRecord = true,
            PrepareHeaderForMatch = arguments => arguments.Header.Trim().ToLowerInvariant(),
            MissingFieldFound = null,
            BadDataFound = null,
            IgnoreBlankLines = true,
        };

        using var reader = new StringReader(text);
        using var csv = new CsvReader(reader, configuration);
        if (!csv.Read() || !csv.ReadHeader() || csv.HeaderRecord is null)
        {
            return StockImportErrors.HeaderMissing();
        }

        var header = csv.HeaderRecord.Select(column => column.Trim().ToLowerInvariant()).ToHashSet();
        if (!header.Contains("sku") || !header.Contains("quantity"))
        {
            return StockImportErrors.HeaderIncomplete();
        }

        var hasCost = header.Contains("unit_cost");
        var rows = new List<InitialStockRow>();
        var errors = new List<FieldError>();
        var number = 0;
        while (csv.Read())
        {
            number++;
            if (rows.Count + errors.Count >= InitialStockLimits.MaxRows)
            {
                return StockImportErrors.TooManyRows(InitialStockLimits.MaxRows);
            }

            var sku = (csv.GetField("sku") ?? string.Empty).Trim();
            var quantityText = (csv.GetField("quantity") ?? string.Empty).Trim();
            var costText = hasCost ? (csv.GetField("unit_cost") ?? string.Empty).Trim() : string.Empty;

            if (sku.Length == 0)
            {
                errors.Add(new FieldError($"rows[{number}].sku", "required", "the SKU is required"));
                continue;
            }

            if (!decimal.TryParse(quantityText, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var quantity))
            {
                errors.Add(new FieldError($"rows[{number}].quantity", ErrorCodes.InvalidQuantity, "the quantity is not a number"));
                continue;
            }

            decimal? cost = null;
            if (costText.Length > 0)
            {
                if (!decimal.TryParse(costText, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed))
                {
                    errors.Add(new FieldError($"rows[{number}].unit_cost", "invalid", "the unit cost is not a number"));
                    continue;
                }

                cost = parsed;
            }

            rows.Add(new InitialStockRow(number, sku, quantity, cost));
        }

        return errors.Count > 0
            ? StockImportErrors.UnreadableRows(errors)
            : Result<IReadOnlyList<InitialStockRow>>.Success(rows);
    }
}
