// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>One variant of a physical count: what the system said when it was counted, what was counted and, after posting, the difference applied.</summary>
public sealed class StockCountLine : VersionedEntity<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private StockCountLine()
    {
    }

    /// <summary>Gets the count the line belongs to.</summary>
    public Guid CountId { get; private set; }

    /// <summary>Gets the 1-based position of the line in the count.</summary>
    public int LineNo { get; private set; }

    /// <summary>Gets the variant counted.</summary>
    public Guid VariantId { get; private set; }

    /// <summary>Gets the on_hand the system had when the line was last counted; null until counted.</summary>
    public decimal? ExpectedQuantity { get; private set; }

    /// <summary>Gets the quantity counted; null until counted.</summary>
    public decimal? CountedQuantity { get; private set; }

    /// <summary>Gets the instant the line was last counted.</summary>
    public DateTimeOffset? CountedAt { get; private set; }

    /// <summary>Gets the user that last counted the line.</summary>
    public Guid? CountedBy { get; private set; }

    /// <summary>Gets a value indicating whether the quantity is the zero the ZERO policy filled in when the count was submitted.</summary>
    public bool IsZeroFilled { get; private set; }

    /// <summary>Gets the cost of the adjustment movement, set when the count is posted.</summary>
    public decimal? UnitCostAtPost { get; private set; }

    /// <summary>Gets the difference applied when the count was posted.</summary>
    public decimal? Difference { get; private set; }

    /// <summary>Gets the ledger movement the posting wrote for this line, if any.</summary>
    public Guid? MovementId { get; private set; }

    /// <summary>Gets the difference of the line: the stored one once posted, otherwise counted minus expected; null while uncounted.</summary>
    public decimal? EffectiveDifference => Difference ?? (CountedQuantity - ExpectedQuantity);

    internal static StockCountLine Create(Guid countId, int lineNo, Guid variantId) =>
        new() { Id = Guid.CreateVersion7(), CountId = countId, LineNo = lineNo, VariantId = variantId };

    internal void Record(CountMode mode, decimal quantity, decimal onHand, Guid? by, DateTimeOffset now)
    {
        CountedQuantity = mode == CountMode.Add ? (CountedQuantity ?? 0m) + quantity : quantity;
        ExpectedQuantity = onHand;
        CountedAt = now;
        CountedBy = by;
        IsZeroFilled = false;
    }

    internal void FillZero(decimal onHand, Guid? by, DateTimeOffset now)
    {
        Record(CountMode.Set, 0m, onHand, by, now);
        IsZeroFilled = true;
    }

    internal void ClearZeroFill()
    {
        CountedQuantity = null;
        ExpectedQuantity = null;
        CountedAt = null;
        CountedBy = null;
        IsZeroFilled = false;
    }

    internal void RecordPosted(decimal difference, decimal? unitCost, Guid? movementId)
    {
        Difference = difference;
        UnitCostAtPost = unitCost;
        MovementId = movementId;
    }
}
