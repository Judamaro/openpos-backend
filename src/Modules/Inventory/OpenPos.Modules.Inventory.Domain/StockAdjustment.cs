// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>
/// Stock adjustment (INV-01): DRAFT until posted, then POSTED. It is never edited: it is reverted by an inverse adjustment that
/// references it (<see cref="ReversesId"/>), which marks the original REVERSED.
/// </summary>
public sealed class StockAdjustment : AggregateRoot<Guid>
{
    private readonly List<StockAdjustmentLine> _lines = [];

    /// <summary>Required by Entity Framework Core.</summary>
    private StockAdjustment()
    {
    }

    /// <summary>Gets the branch whose stock the adjustment changes.</summary>
    public Guid BranchId { get; private set; }

    /// <summary>Gets the sequential number of the adjustment per branch.</summary>
    public long Number { get; private set; }

    /// <summary>Gets the lifecycle status.</summary>
    public AdjustmentStatus Status { get; private set; }

    /// <summary>Gets the code of the adjustment reason.</summary>
    public string ReasonCode { get; private set; } = string.Empty;

    /// <summary>Gets the free-text note, if any.</summary>
    public string? Note { get; private set; }

    /// <summary>Gets the adjustment this one reverts; null for ordinary adjustments.</summary>
    public Guid? ReversesId { get; private set; }

    /// <summary>Gets the user that posted the adjustment, if known.</summary>
    public Guid? PostedBy { get; private set; }

    /// <summary>Gets the instant the adjustment was posted.</summary>
    public DateTimeOffset? PostedAt { get; private set; }

    /// <summary>Gets Σ |quantity| × unit cost, computed when posting.</summary>
    public decimal? TotalValue { get; private set; }

    /// <summary>Gets the lines of the adjustment.</summary>
    public IReadOnlyList<StockAdjustmentLine> Lines => _lines;

    /// <summary>Formats an adjustment number for display (<c>AJ-000042</c>).</summary>
    /// <param name="number">The sequential number.</param>
    /// <returns>The display code.</returns>
    public static string Format(long number) => $"AJ-{number:D6}";

    /// <summary>Creates a DRAFT adjustment after checking the note against the reason and every line.</summary>
    /// <param name="id">Client-chosen identifier, or null to generate one.</param>
    /// <param name="branchId">Branch whose stock changes.</param>
    /// <param name="number">Sequential number of the branch.</param>
    /// <param name="reason">The adjustment reason.</param>
    /// <param name="note">Free-text note.</param>
    /// <param name="lines">Drafts of the lines.</param>
    /// <returns>The adjustment, or the first validation failure.</returns>
    public static Result<StockAdjustment> Create(Guid? id, Guid branchId, long number, AdjustmentReason reason, string? note, IReadOnlyList<AdjustmentLineDraft> lines)
    {
        if (lines.Count == 0)
        {
            return StockAdjustmentErrors.LinesRequired();
        }

        var noteCheck = reason.CheckNote(note);
        if (noteCheck.IsFailure)
        {
            return noteCheck.Error;
        }

        var adjustment = new StockAdjustment
        {
            Id = id ?? Guid.CreateVersion7(),
            BranchId = branchId,
            Number = number,
            Status = AdjustmentStatus.Draft,
            ReasonCode = reason.Code,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
        };

        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            if (line.QuantityDelta == 0 || decimal.Round(line.QuantityDelta, 3) != line.QuantityDelta)
            {
                return StockAdjustmentErrors.InvalidLineQuantity(index);
            }

            if (line.UnitCost is < 0)
            {
                return StockAdjustmentErrors.NegativeLineCost(index);
            }

            if (!reason.AllowsDelta(line.QuantityDelta))
            {
                return StockAdjustmentErrors.ReasonDirectionMismatch(index, reason.Name);
            }

            adjustment._lines.Add(StockAdjustmentLine.Create(adjustment.Id, index + 1, line.VariantId, line.QuantityDelta, line.UnitCost));
        }

        return adjustment;
    }

    /// <summary>The inverse of a POSTED adjustment: opposite deltas at the costs of the original, referencing it.</summary>
    /// <param name="original">The adjustment to revert.</param>
    /// <param name="id">Client-chosen identifier, or null to generate one.</param>
    /// <param name="number">Sequential number of the reversal.</param>
    /// <param name="note">Optional note appended to the generated one.</param>
    /// <returns>The DRAFT reversal, or INVALID_STATE when the original cannot be reversed.</returns>
    public static Result<StockAdjustment> CreateReversal(StockAdjustment original, Guid? id, long number, string? note)
    {
        if (original.Status != AdjustmentStatus.Posted || original.ReversesId is not null)
        {
            return StockAdjustmentErrors.NotReversible(original.Status, original.ReversesId is not null);
        }

        var reversal = new StockAdjustment
        {
            Id = id ?? Guid.CreateVersion7(),
            BranchId = original.BranchId,
            Number = number,
            Status = AdjustmentStatus.Draft,
            ReasonCode = original.ReasonCode,
            Note = string.IsNullOrWhiteSpace(note) ? $"Reversal of {Format(original.Number)}" : $"Reversal of {Format(original.Number)}: {note.Trim()}",
            ReversesId = original.Id,
        };

        foreach (var line in original.Lines)
        {
            reversal._lines.Add(StockAdjustmentLine.Create(reversal.Id, line.LineNo, line.VariantId, -line.QuantityDelta, line.UnitCost));
        }

        return reversal;
    }

    /// <summary>Confirms a draft atomically with the stock movements: records the cost of each line and the total value.</summary>
    /// <param name="postedBy">User that posts the adjustment.</param>
    /// <param name="now">Current instant.</param>
    /// <param name="lineCosts">Actual unit cost per line id.</param>
    /// <param name="totalValue">Σ |quantity| × unit cost of the movements.</param>
    /// <returns>Success, or INVALID_STATE when the adjustment is not a DRAFT.</returns>
    public Result Post(Guid? postedBy, DateTimeOffset now, IReadOnlyDictionary<Guid, decimal> lineCosts, decimal totalValue)
    {
        if (Status != AdjustmentStatus.Draft)
        {
            return StockAdjustmentErrors.NotDraft(Status);
        }

        foreach (var line in _lines.Where(adjustmentLine => lineCosts.ContainsKey(adjustmentLine.Id)))
        {
            line.RecordCost(lineCosts[line.Id]);
        }

        Status = AdjustmentStatus.Posted;
        PostedBy = postedBy;
        PostedAt = now;
        TotalValue = totalValue;
        return Result.Success();
    }

    /// <summary>Called on the original when its reversal was posted.</summary>
    /// <returns>Success, or INVALID_STATE when the adjustment is not POSTED.</returns>
    public Result MarkReversed()
    {
        if (Status != AdjustmentStatus.Posted)
        {
            return StockAdjustmentErrors.NotPosted(Status);
        }

        Status = AdjustmentStatus.Reversed;
        return Result.Success();
    }
}
