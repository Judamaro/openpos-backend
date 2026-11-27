// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Inventory.Domain;

public enum AdjustmentStatus
{
    Draft,
    Posted,
    Reversed,
}

/// <summary>One variant and its signed change in an adjustment. The unit cost is the cost of an entry; it is filled with the actual cost when posted.</summary>
public sealed class StockAdjustmentLine
{
    private StockAdjustmentLine()
    {
    }

    public Guid Id { get; private set; }

    public Guid AdjustmentId { get; private set; }

    public int LineNo { get; private set; }

    public Guid VariantId { get; private set; }

    public decimal QuantityDelta { get; private set; }

    public decimal? UnitCost { get; private set; }

    internal static StockAdjustmentLine Create(Guid adjustmentId, int lineNo, Guid variantId, decimal delta, decimal? unitCost) =>
        new() { Id = Guid.CreateVersion7(), AdjustmentId = adjustmentId, LineNo = lineNo, VariantId = variantId, QuantityDelta = delta, UnitCost = unitCost };

    internal void RecordCost(decimal unitCost) => UnitCost = unitCost;
}

/// <summary>Draft of a line, before the adjustment exists.</summary>
public sealed record AdjustmentLineDraft(Guid VariantId, decimal QuantityDelta, decimal? UnitCost);

/// <summary>
/// Stock adjustment (INV-01): DRAFT until posted, then POSTED. It is never edited: it is reverted by an inverse adjustment that
/// references it (<see cref="ReversesId"/>), which marks the original REVERSED.
/// </summary>
public sealed class StockAdjustment : AggregateRoot<Guid>
{
    private readonly List<StockAdjustmentLine> _lines = [];

    private StockAdjustment()
    {
    }

    public Guid BranchId { get; private set; }

    /// <summary>Sequential per branch.</summary>
    public long Number { get; private set; }

    public AdjustmentStatus Status { get; private set; }

    public string ReasonCode { get; private set; } = string.Empty;

    public string? Note { get; private set; }

    /// <summary>The adjustment this one reverts; null for ordinary adjustments.</summary>
    public Guid? ReversesId { get; private set; }

    public Guid? PostedBy { get; private set; }

    public DateTimeOffset? PostedAt { get; private set; }

    /// <summary>Σ |quantity| × unit cost, computed when posting.</summary>
    public decimal? TotalValue { get; private set; }

    public IReadOnlyList<StockAdjustmentLine> Lines => _lines;

    public static string Format(long number) => $"AJ-{number:D6}";

    public static Result<StockAdjustment> Create(Guid? id, Guid branchId, long number, AdjustmentReason reason, string? note, IReadOnlyList<AdjustmentLineDraft> lines)
    {
        if (lines.Count == 0)
        {
            return Error.Validation("lines", "an adjustment needs at least one line", "required");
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

        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (line.QuantityDelta == 0 || decimal.Round(line.QuantityDelta, 3) != line.QuantityDelta)
            {
                return Error.Validation($"lines[{i}].quantity_delta", "must be non-zero with at most 3 decimals", ErrorCodes.InvalidQuantity);
            }

            if (line.UnitCost is < 0)
            {
                return Error.Validation($"lines[{i}].unit_cost", "must not be negative");
            }

            if (!reason.AllowsDelta(line.QuantityDelta))
            {
                return Error.Validation($"lines[{i}].quantity_delta", $"the reason '{reason.Name}' does not allow this direction", "reason_direction_mismatch");
            }

            adjustment._lines.Add(StockAdjustmentLine.Create(adjustment.Id, i + 1, line.VariantId, line.QuantityDelta, line.UnitCost));
        }

        return adjustment;
    }

    /// <summary>The inverse of a POSTED adjustment: opposite deltas at the costs of the original, referencing it.</summary>
    public static Result<StockAdjustment> CreateReversal(StockAdjustment original, Guid? id, long number, string? note)
    {
        if (original.Status != AdjustmentStatus.Posted || original.ReversesId is not null)
        {
            return Error.From(ErrorCodes.InvalidState, detail: original.ReversesId is not null
                ? "a reversal cannot be reversed"
                : $"only a POSTED adjustment can be reversed (it is {original.Status.ToString().ToUpperInvariant()})");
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
    public Result Post(Guid? postedBy, DateTimeOffset now, IReadOnlyDictionary<Guid, decimal> lineCosts, decimal totalValue)
    {
        if (Status != AdjustmentStatus.Draft)
        {
            return Error.From(ErrorCodes.InvalidState, detail: $"the adjustment is {Status.ToString().ToUpperInvariant()}, not DRAFT");
        }

        foreach (var line in _lines.Where(l => lineCosts.ContainsKey(l.Id)))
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
    public Result MarkReversed()
    {
        if (Status != AdjustmentStatus.Posted)
        {
            return Error.From(ErrorCodes.InvalidState, detail: $"the adjustment is {Status.ToString().ToUpperInvariant()}, not POSTED");
        }

        Status = AdjustmentStatus.Reversed;
        return Result.Success();
    }
}
