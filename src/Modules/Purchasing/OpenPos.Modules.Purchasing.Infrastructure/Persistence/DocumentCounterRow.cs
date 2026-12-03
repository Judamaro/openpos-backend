// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Infrastructure.Persistence;

/// <summary>Counter behind the numbers of a kind of purchasing document (<c>PO</c> for purchase orders, <c>GR</c> for goods receipts), global to the business.</summary>
internal sealed class DocumentCounterRow
{
    /// <summary>Gets or sets the kind of document.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Gets or sets the last number handed out.</summary>
    public long LastNumber { get; set; }
}
