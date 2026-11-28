// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Domain;

/// <summary>Row of <c>platform.idempotency_keys</c>: the stored response of a request replayed with the same key.</summary>
public sealed class IdempotencyKeyRecord
{
    /// <summary>Gets or sets the idempotency key sent by the client.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Gets or sets the hash of the original request, used to detect a key reused with another payload.</summary>
    public string RequestHash { get; set; } = string.Empty;

    /// <summary>Gets or sets the HTTP status code of the stored response.</summary>
    public int StatusCode { get; set; }

    /// <summary>Gets or sets the body of the stored response.</summary>
    public string ResponseBody { get; set; } = string.Empty;

    /// <summary>Gets or sets the moment the key was recorded.</summary>
    public DateTimeOffset CreatedAt { get; set; }
}
