// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Application.Abstractions.Pagination;

/// <summary>Opaque cursor encoding: base64url over the JSON of a small position record.</summary>
public static class CursorCodec
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Encodes a position as an opaque cursor.</summary>
    /// <typeparam name="T">Position type.</typeparam>
    /// <param name="position">Position to encode.</param>
    /// <returns>The base64url cursor.</returns>
    public static string Encode<T>(T position)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(position, Json);
        return Base64Url.EncodeToString(bytes);
    }

    /// <summary>Decodes a cursor produced by <see cref="Encode{T}"/>.</summary>
    /// <typeparam name="T">Position type.</typeparam>
    /// <param name="cursor">Cursor sent by the client.</param>
    /// <param name="position">The decoded position when successful.</param>
    /// <returns>True when the cursor is valid.</returns>
    public static bool TryDecode<T>(string? cursor, [NotNullWhen(true)] out T? position)
    {
        position = default;
        if (string.IsNullOrWhiteSpace(cursor))
        {
            return false;
        }

        try
        {
            var bytes = Base64Url.DecodeFromChars(cursor);
            position = JsonSerializer.Deserialize<T>(Encoding.UTF8.GetString(bytes), Json);
            return position is not null;
        }
        catch (Exception exception) when (exception is FormatException or JsonException or ArgumentException)
        {
            return false;
        }
    }
}
