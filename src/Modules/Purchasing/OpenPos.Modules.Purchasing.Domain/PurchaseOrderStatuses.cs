// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Domain;

/// <summary>Wire names of the purchase order and goods receipt statuses (UPPER_SNAKE).</summary>
public static class PurchaseOrderStatuses
{
    /// <summary>Gets the wire name of a purchase order status.</summary>
    /// <param name="status">The status.</param>
    /// <returns>The upper snake case name, e.g. <c>PARTIALLY_RECEIVED</c>.</returns>
    public static string ToWire(PurchaseOrderStatus status) => status switch
    {
        PurchaseOrderStatus.Draft => "DRAFT",
        PurchaseOrderStatus.Approved => "APPROVED",
        PurchaseOrderStatus.PartiallyReceived => "PARTIALLY_RECEIVED",
        PurchaseOrderStatus.Received => "RECEIVED",
        PurchaseOrderStatus.Cancelled => "CANCELLED",
        PurchaseOrderStatus.Closed => "CLOSED",
        _ => status.ToString().ToUpperInvariant(),
    };

    /// <summary>Parses the wire name of a purchase order status.</summary>
    /// <param name="value">The wire name, in any case.</param>
    /// <returns>The status, or null when the text is not a status.</returns>
    public static PurchaseOrderStatus? Parse(string? value) => value?.Trim().ToUpperInvariant() switch
    {
        "DRAFT" => PurchaseOrderStatus.Draft,
        "APPROVED" => PurchaseOrderStatus.Approved,
        "PARTIALLY_RECEIVED" => PurchaseOrderStatus.PartiallyReceived,
        "RECEIVED" => PurchaseOrderStatus.Received,
        "CANCELLED" => PurchaseOrderStatus.Cancelled,
        "CLOSED" => PurchaseOrderStatus.Closed,
        _ => null,
    };
}
