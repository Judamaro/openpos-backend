// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Domain;

/// <summary>What a <see cref="FactProjection"/> record says was projected for a sale.</summary>
public enum FactProjectionKind
{
    /// <summary>The rows of the completed sale.</summary>
    Completed,

    /// <summary>The void rows of the sale.</summary>
    Voided,
}
