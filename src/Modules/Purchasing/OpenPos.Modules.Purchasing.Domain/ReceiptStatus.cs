// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Domain;

/// <summary>Lifecycle of a goods receipt (COM-03 RN-1).</summary>
public enum ReceiptStatus
{
    /// <summary>Being prepared; lines can change and no stock has moved.</summary>
    Draft,

    /// <summary>The goods entered the stock; final, never edited or reverted.</summary>
    Posted,

    /// <summary>Abandoned before posting; final.</summary>
    Cancelled,
}
