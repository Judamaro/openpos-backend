// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel;

/// <summary>Rules for the identifiers that clients generate (decision D-06: UUID version 7, creatable offline and sortable).</summary>
public static class ClientIds
{
    /// <summary>True for a UUID of version 7 with the RFC 9562 variant.</summary>
    /// <param name="id">The identifier.</param>
    /// <returns>Whether <paramref name="id"/> is a UUID v7.</returns>
    public static bool IsUuidV7(Guid id) => id.Version == 7 && id.Variant is >= 8 and <= 11;
}
