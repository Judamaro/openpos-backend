// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenPos.SharedKernel.Json;

/// <summary>
/// Serializes decimals as strings with a fixed number of decimals (<c>"12500.0000"</c>). On input it accepts a string
/// or a JSON number, rejecting values with more decimals than allowed (money is never a float).
/// </summary>
public abstract class DecimalStringConverter(int scale) : JsonConverter<decimal>
{
    public int Scale { get; } = scale;

    public override decimal Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        decimal value;
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
                if (!decimal.TryParse(reader.GetString(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value))
                {
                    throw new JsonException("Expected a decimal string such as \"12500.0000\".");
                }

                break;
            case JsonTokenType.Number:
                value = reader.GetDecimal();
                break;
            default:
                throw new JsonException("Expected a decimal string.");
        }

        if (decimal.Round(value, Scale) != value)
        {
            throw new JsonException($"At most {Scale} decimals are allowed.");
        }

        return value;
    }

    public override void Write(Utf8JsonWriter writer, decimal value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString("F" + Scale.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));
}

/// <summary>Money: four decimals.</summary>
public sealed class MoneyStringConverter() : DecimalStringConverter(4);

/// <summary>Tax rates: six decimals (<c>numeric(9,6)</c>).</summary>
public sealed class RateStringConverter() : DecimalStringConverter(6);

/// <summary>Quantities: three decimals.</summary>
public sealed class QuantityStringConverter() : DecimalStringConverter(3);

public sealed class NullableDecimalStringConverter(DecimalStringConverter inner) : JsonConverter<decimal?>
{
    public override decimal? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.Null ? null : inner.Read(ref reader, typeof(decimal), options);

    public override void Write(Utf8JsonWriter writer, decimal? value, JsonSerializerOptions options)
    {
        if (value is null)
        {
            writer.WriteNullValue();
        }
        else
        {
            inner.Write(writer, value.Value, options);
        }
    }
}

/// <summary>Marks a <see cref="decimal"/> (or nullable) DTO property as money: JSON string with 4 decimals.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class MoneyStringAttribute : JsonConverterAttribute
{
    public override JsonConverter? CreateConverter(Type typeToConvert) => DecimalConverterFactory.Create(typeToConvert, new MoneyStringConverter());
}

/// <summary>Marks a <see cref="decimal"/> (or nullable) DTO property as a quantity: JSON string with 3 decimals.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class QuantityStringAttribute : JsonConverterAttribute
{
    public override JsonConverter? CreateConverter(Type typeToConvert) => DecimalConverterFactory.Create(typeToConvert, new QuantityStringConverter());
}

/// <summary>Marks a <see cref="decimal"/> (or nullable) DTO property as a tax rate: JSON string with 6 decimals.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class RateStringAttribute : JsonConverterAttribute
{
    public override JsonConverter? CreateConverter(Type typeToConvert) => DecimalConverterFactory.Create(typeToConvert, new RateStringConverter());
}

internal static class DecimalConverterFactory
{
    public static JsonConverter Create(Type typeToConvert, DecimalStringConverter converter)
    {
        if (typeToConvert == typeof(decimal))
        {
            return converter;
        }

        if (typeToConvert == typeof(decimal?))
        {
            return new NullableDecimalStringConverter(converter);
        }

        throw new InvalidOperationException($"[MoneyString]/[QuantityString] can only be applied to decimal properties, not {typeToConvert}.");
    }
}
