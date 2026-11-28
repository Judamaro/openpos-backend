// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Messaging;

/// <summary>SHA-256 over the request type and its canonical JSON, excluding the idempotency key itself.</summary>
internal static class RequestHasher
{
    /// <summary>Hashes a request ignoring its idempotency key.</summary>
    /// <param name="request">The command being dispatched.</param>
    /// <returns>Lowercase hexadecimal SHA-256.</returns>
    public static string Hash(object request)
    {
        var node = JsonSerializer.SerializeToNode(request, request.GetType(), InternalJson.Options) as JsonObject ?? [];
        foreach (var property in request.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.Name == nameof(IIdempotentCommand.IdempotencyKey))
            {
                node.Remove(InternalJson.Options.PropertyNamingPolicy?.ConvertName(property.Name) ?? property.Name);
            }
        }

        var canonical = request.GetType().FullName + "|" + CanonicalJson.Canonicalize(node);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }
}
