// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenPos.SharedKernel;

/// <summary>
/// A PATCH field that distinguishes "absent" (<see cref="IsSet"/> false: leave unchanged) from an explicit JSON <c>null</c>
/// (<see cref="IsSet"/> true and a null value: clear it).
/// </summary>
[JsonConverter(typeof(PatchableJsonConverterFactory))]
public readonly record struct Patchable<T>(bool IsSet, T? Value)
{
    public static Patchable<T> Unset => default;

    public static Patchable<T> Of(T? value) => new(true, value);
}

internal sealed class PatchableJsonConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) =>
        typeToConvert.IsGenericType && typeToConvert.GetGenericTypeDefinition() == typeof(Patchable<>);

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(PatchableJsonConverter<>).MakeGenericType(typeToConvert.GetGenericArguments()[0]))!;
}

internal sealed class PatchableJsonConverter<T> : JsonConverter<Patchable<T>>
{
    public override bool HandleNull => true;

    public override Patchable<T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return Patchable<T>.Of(default);
        }

        return Patchable<T>.Of(JsonSerializer.Deserialize<T>(ref reader, options));
    }

    public override void Write(Utf8JsonWriter writer, Patchable<T> value, JsonSerializerOptions options)
    {
        if (!value.IsSet || value.Value is null)
        {
            writer.WriteNullValue();
            return;
        }

        JsonSerializer.Serialize(writer, value.Value, options);
    }
}
