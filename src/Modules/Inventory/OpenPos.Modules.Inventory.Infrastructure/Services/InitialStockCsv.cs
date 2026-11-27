// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Globalization;
using System.Text;
using CsvHelper;
using CsvHelper.Configuration;
using OpenPos.Modules.Inventory.Application.Imports;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Inventory.Infrastructure.Services;

/// <summary>Reads the initial-stock CSV (<c>sku,quantity,unit_cost</c>; UTF-8, comma or semicolon). Quantities and costs use a decimal point.</summary>
internal static class InitialStockCsv
{
    public static Result<IReadOnlyList<InitialStockRow>> Parse(byte[] bytes)
    {
        string text;
        try
        {
            text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (ArgumentException)
        {
            return Error.From(ErrorCodes.InvalidEncoding, detail: "The file must be UTF-8");
        }

        text = text.TrimStart('﻿');
        var firstLine = text.Split('\n', 2)[0];
        var delimiter = firstLine.Contains(';', StringComparison.Ordinal) && !firstLine.Contains(',', StringComparison.Ordinal) ? ";" : ",";

        var configuration = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            Delimiter = delimiter,
            HasHeaderRecord = true,
            PrepareHeaderForMatch = args => args.Header.Trim().ToLowerInvariant(),
            MissingFieldFound = null,
            BadDataFound = null,
            IgnoreBlankLines = true,
        };

        using var reader = new StringReader(text);
        using var csv = new CsvReader(reader, configuration);
        if (!csv.Read() || !csv.ReadHeader() || csv.HeaderRecord is null)
        {
            return Error.From(ErrorCodes.MissingHeader, detail: "The file has no header row (sku,quantity,unit_cost)");
        }

        var header = csv.HeaderRecord.Select(h => h.Trim().ToLowerInvariant()).ToHashSet();
        if (!header.Contains("sku") || !header.Contains("quantity"))
        {
            return Error.From(ErrorCodes.MissingHeader, detail: "The header must contain at least sku and quantity (unit_cost is optional)");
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
                return Error.From(ErrorCodes.LineLimitExceeded, detail: $"at most {InitialStockLimits.MaxRows} rows are accepted");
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
            ? Error.From(ErrorCodes.ValidationFailed, detail: $"{errors.Count} row(s) could not be read; nothing was imported", errors: errors)
            : Result<IReadOnlyList<InitialStockRow>>.Success(rows);
    }
}
