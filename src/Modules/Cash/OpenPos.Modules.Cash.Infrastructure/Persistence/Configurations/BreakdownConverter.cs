// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Infrastructure.Persistence.Configurations;

/// <summary>JSON text of a cash breakdown: <c>{"50000": 2, "20000": 1}</c>.</summary>
internal sealed class BreakdownConverter() : ValueConverter<CashBreakdown?, string?>(
    value => value == null ? null : JsonSerializer.Serialize(value.Counts.ToDictionary(count => count.Key.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture), item => item.Value), (JsonSerializerOptions?)null),
    text => FromJson(text))
{
    private static CashBreakdown? FromJson(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var counts = JsonSerializer.Deserialize<Dictionary<string, int>>(text) ?? [];
        return CashBreakdown.Create(counts.Select(count => (decimal.Parse(count.Key, System.Globalization.CultureInfo.InvariantCulture), count.Value))).Value;
    }
}
