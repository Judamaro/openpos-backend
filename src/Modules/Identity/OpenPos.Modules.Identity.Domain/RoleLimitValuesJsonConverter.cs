// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenPos.Modules.Identity.Domain;

/// <summary>
/// JSON form of <see cref="RoleLimitValues"/> used by the API and by the <c>limits</c> column:
/// <c>{ "max_discount_percent": 5, "max_void_amount": "0.0000" }</c>. Money is a string (spec 0.1); both accept a number or a string
/// on input; a missing or null member means unlimited.
/// </summary>
public sealed class RoleLimitValuesJsonConverter : JsonConverter<RoleLimitValues>
{
    public override RoleLimitValues Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return RoleLimitValues.Unlimited;
        }

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("Expected an object such as { \"max_discount_percent\": 5, \"max_void_amount\": \"0.0000\" }.");
        }

        decimal? discount = null;
        decimal? voidAmount = null;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            var name = reader.GetString();
            reader.Read();
            var value = ReadDecimal(ref reader);
            switch (name)
            {
                case "max_discount_percent":
                    discount = value;
                    break;
                case "max_void_amount":
                    voidAmount = value;
                    break;
            }
        }

        return new RoleLimitValues(discount, voidAmount);
    }

    public override void Write(Utf8JsonWriter writer, RoleLimitValues value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        if (value.MaxDiscountPercent is { } discount)
        {
            writer.WriteNumber("max_discount_percent", discount);
        }
        else
        {
            writer.WriteNull("max_discount_percent");
        }

        if (value.MaxVoidAmount is { } amount)
        {
            writer.WriteString("max_void_amount", amount.ToString("F4", CultureInfo.InvariantCulture));
        }
        else
        {
            writer.WriteNull("max_void_amount");
        }

        writer.WriteEndObject();
    }

    private static decimal? ReadDecimal(ref Utf8JsonReader reader) =>
        reader.TokenType switch
        {
            JsonTokenType.Null => null,
            JsonTokenType.Number => reader.GetDecimal(),
            JsonTokenType.String when decimal.TryParse(reader.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => throw new JsonException("Limits must be numbers or decimal strings."),
        };
}
