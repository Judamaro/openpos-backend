// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Buffers.Text;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;

namespace OpenPos.Application.Abstractions.Pagination;

/// <summary>Opaque cursor encoding: base64url over the JSON of a small position record.</summary>
public static class CursorCodec
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string Encode<T>(T position)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(position, Json);
        return Base64Url.EncodeToString(bytes);
    }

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
        catch (Exception ex) when (ex is FormatException or JsonException or ArgumentException)
        {
            return false;
        }
    }
}
