// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>One row of <c>price_history</c>: append-only record of a price or cost change (CAT-01 RN-8).</summary>
public sealed class PriceHistoryEntry
{
    /// <summary>Required by Entity Framework Core.</summary>
    private PriceHistoryEntry()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PriceHistoryEntry" /> class.</summary>
    /// <param name="variantId">The variant whose price changed.</param>
    /// <param name="oldPrice">The price before the change.</param>
    /// <param name="newPrice">The price after the change.</param>
    /// <param name="oldCost">The cost before the change.</param>
    /// <param name="newCost">The cost after the change.</param>
    /// <param name="changedBy">The user who made the change, if known.</param>
    /// <param name="changedAt">The instant of the change.</param>
    /// <param name="reason">The reason given for the change, if any.</param>
    public PriceHistoryEntry(Guid variantId, decimal oldPrice, decimal newPrice, decimal oldCost, decimal newCost, Guid? changedBy, DateTimeOffset changedAt, string? reason)
    {
        Id = Guid.CreateVersion7();
        VariantId = variantId;
        OldPrice = oldPrice;
        NewPrice = newPrice;
        OldCost = oldCost;
        NewCost = newCost;
        ChangedBy = changedBy;
        ChangedAt = changedAt;
        Reason = reason;
    }

    /// <summary>Gets the identifier of the row.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the variant whose price changed.</summary>
    public Guid VariantId { get; private set; }

    /// <summary>Gets the price before the change.</summary>
    public decimal OldPrice { get; private set; }

    /// <summary>Gets the price after the change.</summary>
    public decimal NewPrice { get; private set; }

    /// <summary>Gets the cost before the change.</summary>
    public decimal OldCost { get; private set; }

    /// <summary>Gets the cost after the change.</summary>
    public decimal NewCost { get; private set; }

    /// <summary>Gets the user who made the change, if known.</summary>
    public Guid? ChangedBy { get; private set; }

    /// <summary>Gets the instant of the change.</summary>
    public DateTimeOffset ChangedAt { get; private set; }

    /// <summary>Gets the reason given for the change, if any.</summary>
    public string? Reason { get; private set; }
}
