// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel;

/// <summary>
/// Marks an identifier that the client may choose when it creates a record (D-06: client-generated UUID v7, so records can be created
/// offline). The dispatcher rejects a value that is not a UUID version 7 with a VALIDATION_FAILED field error.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter | AttributeTargets.Field)]
public sealed class ClientGeneratedIdAttribute : Attribute
{
}
