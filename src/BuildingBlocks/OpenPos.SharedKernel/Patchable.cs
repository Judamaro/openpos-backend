// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel;

/// <summary>
/// A PATCH field that distinguishes "absent" (<see cref="IsSet"/> false: leave unchanged) from an explicit JSON <c>null</c>
/// (<see cref="IsSet"/> true and a null value: clear it).
/// </summary>
/// <typeparam name="T">Type of the patched value.</typeparam>
/// <param name="IsSet">Whether the field was present in the request.</param>
/// <param name="Value">Value sent by the client; null when the field was explicitly cleared.</param>
[JsonConverter(typeof(PatchableJsonConverterFactory))]
public readonly record struct Patchable<T>(bool IsSet, T? Value)
{
    /// <summary>Gets a field that was absent from the request (leave unchanged).</summary>
    public static Patchable<T> Unset => default;

    /// <summary>Creates a field that was present in the request.</summary>
    /// <param name="value">Value sent by the client; null clears the field.</param>
    /// <returns>A set field carrying <paramref name="value"/>.</returns>
    public static Patchable<T> Of(T? value) => new(true, value);
}

/// <summary>Creates the <see cref="PatchableJsonConverter{T}"/> for any closed <see cref="Patchable{T}"/>.</summary>
internal sealed class PatchableJsonConverterFactory : JsonConverterFactory
{
    /// <inheritdoc />
    public override bool CanConvert(Type typeToConvert) =>
        typeToConvert.IsGenericType && typeToConvert.GetGenericTypeDefinition() == typeof(Patchable<>);

    /// <inheritdoc />
    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(PatchableJsonConverter<>).MakeGenericType(typeToConvert.GetGenericArguments()[0]))!;
}

/// <summary>Reads a present JSON value (including <c>null</c>) as a set <see cref="Patchable{T}"/>.</summary>
/// <typeparam name="T">Type of the patched value.</typeparam>
internal sealed class PatchableJsonConverter<T> : JsonConverter<Patchable<T>>
{
    /// <inheritdoc />
    public override bool HandleNull => true;

    /// <inheritdoc />
    public override Patchable<T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return Patchable<T>.Of(default);
        }

        return Patchable<T>.Of(JsonSerializer.Deserialize<T>(ref reader, options));
    }

    /// <inheritdoc />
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
