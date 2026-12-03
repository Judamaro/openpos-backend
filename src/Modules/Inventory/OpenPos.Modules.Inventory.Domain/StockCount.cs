// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>
/// Physical count (INV-04): OPEN while counting, SUBMITTED while under review, then POSTED (the differences became COUNT_ADJUST movements) or
/// CANCELLED. The expected quantity of each line is a snapshot taken when the line was counted, so a sale made after counting is not counted twice.
/// </summary>
public sealed class StockCount : AggregateRoot<Guid>
{
    private readonly List<StockCountLine> _lines = [];

    /// <summary>Required by Entity Framework Core.</summary>
    private StockCount()
    {
    }

    /// <summary>Gets the branch being counted.</summary>
    public Guid BranchId { get; private set; }

    /// <summary>Gets the sequential number of the count in the branch.</summary>
    public long Number { get; private set; }

    /// <summary>Gets which variants the count covers.</summary>
    public CountScope Scope { get; private set; }

    /// <summary>Gets the lifecycle status.</summary>
    public CountStatus Status { get; private set; }

    /// <summary>Gets the free-text note, if any.</summary>
    public string? Note { get; private set; }

    /// <summary>Gets the policy chosen when the count was submitted; null before.</summary>
    public UncountedPolicy? Uncounted { get; private set; }

    /// <summary>Gets the user that submitted the count.</summary>
    public Guid? SubmittedBy { get; private set; }

    /// <summary>Gets the instant the count was submitted.</summary>
    public DateTimeOffset? SubmittedAt { get; private set; }

    /// <summary>Gets the user that posted the count.</summary>
    public Guid? PostedBy { get; private set; }

    /// <summary>Gets the instant the count was posted.</summary>
    public DateTimeOffset? PostedAt { get; private set; }

    /// <summary>Gets the user that approved the posting when it was above the threshold (the supervisor of an override, or the poster).</summary>
    public Guid? ApprovedBy { get; private set; }

    /// <summary>Gets the instant the count was cancelled.</summary>
    public DateTimeOffset? CancelledAt { get; private set; }

    /// <summary>Gets the lines of the count.</summary>
    public IReadOnlyList<StockCountLine> Lines => _lines;

    /// <summary>Formats a count number for display (<c>CNT-000042</c>).</summary>
    /// <param name="number">The sequential number.</param>
    /// <returns>The display code.</returns>
    public static string Format(long number) => $"CNT-{number:D6}";

    /// <summary>Creates an OPEN count whose lines are the given variants, all still uncounted.</summary>
    /// <param name="id">Identifier of the count.</param>
    /// <param name="branchId">Branch being counted.</param>
    /// <param name="number">Sequential number in the branch.</param>
    /// <param name="scope">FULL or PARTIAL.</param>
    /// <param name="note">Free-text note.</param>
    /// <param name="variantIds">The variants of the scope: every one with stock for FULL, the requested ones for PARTIAL.</param>
    /// <returns>The count, or a validation failure (a PARTIAL count without variants).</returns>
    public static Result<StockCount> Create(Guid id, Guid branchId, long number, CountScope scope, string? note, IEnumerable<Guid> variantIds)
    {
        var distinct = variantIds.Distinct().ToList();
        if (scope == CountScope.Partial && distinct.Count == 0)
        {
            return StockCountErrors.PartialNeedsVariants();
        }

        var count = new StockCount
        {
            Id = id,
            BranchId = branchId,
            Number = number,
            Scope = scope,
            Status = CountStatus.Open,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
        };
        foreach (var variantId in distinct)
        {
            count._lines.Add(StockCountLine.Create(id, count._lines.Count + 1, variantId));
        }

        return count;
    }

    /// <summary>Gets the lines nobody has counted yet.</summary>
    /// <returns>The uncounted lines.</returns>
    public IReadOnlyList<StockCountLine> UncountedLines() => [.. _lines.Where(line => line.CountedQuantity is null)];

    /// <summary>Gets the lines whose posting changes the stock: counted, with a difference other than zero.</summary>
    /// <returns>The lines with a difference.</returns>
    public IReadOnlyList<StockCountLine> LinesWithDifference() =>
        [.. _lines.Where(line => line.EffectiveDifference is { } difference && difference != 0)];

    /// <summary>Records a counted quantity (INV-04 RN-4): SET replaces it, ADD sums it, and in both the expected quantity becomes the current on_hand. A variant outside the scope joins it.</summary>
    /// <param name="variantId">The variant counted.</param>
    /// <param name="mode">SET or ADD.</param>
    /// <param name="quantity">The quantity to record.</param>
    /// <param name="wholeUnitsOnly">Whether the product is sold by unit (only whole quantities).</param>
    /// <param name="onHand">The current on_hand of the variant in the branch, read under its row lock.</param>
    /// <param name="by">User that counts.</param>
    /// <param name="now">Current instant.</param>
    /// <returns>Success, COUNT_NOT_EDITABLE when the count is not OPEN, or INVALID_QUANTITY.</returns>
    public Result Record(Guid variantId, CountMode mode, decimal quantity, bool wholeUnitsOnly, decimal onHand, Guid? by, DateTimeOffset now)
    {
        if (Status != CountStatus.Open)
        {
            return StockCountErrors.NotEditable("record quantities in", Status);
        }

        var line = _lines.FirstOrDefault(existing => existing.VariantId == variantId);
        var resulting = mode == CountMode.Add ? (line?.CountedQuantity ?? 0m) + quantity : quantity;
        var valid = CountQuantityRules.Validate(quantity, wholeUnitsOnly);
        if (valid.IsSuccess)
        {
            valid = CountQuantityRules.Validate(resulting, wholeUnitsOnly);
        }

        if (valid.IsFailure)
        {
            return valid.Error;
        }

        if (line is null)
        {
            line = StockCountLine.Create(Id, _lines.Max(existing => (int?)existing.LineNo) + 1 ?? 1, variantId);
            _lines.Add(line);
        }

        line.Record(mode, quantity, onHand, by, now);
        return Result.Success();
    }

    /// <summary>Sends the count to review (INV-04 RN-6). With ZERO the uncounted lines are counted as 0 against the on_hand of this instant (in FULL only those with on_hand other than 0).</summary>
    /// <param name="policy">What to do with the uncounted lines.</param>
    /// <param name="onHandByVariant">on_hand of the uncounted variants (needed for ZERO).</param>
    /// <param name="by">User that submits.</param>
    /// <param name="now">Current instant.</param>
    /// <returns>Success, or COUNT_NOT_EDITABLE when the count is not OPEN.</returns>
    public Result Submit(UncountedPolicy policy, IReadOnlyDictionary<Guid, decimal> onHandByVariant, Guid? by, DateTimeOffset now)
    {
        if (Status != CountStatus.Open)
        {
            return StockCountErrors.NotEditable("submit", Status);
        }

        if (policy == UncountedPolicy.Zero)
        {
            foreach (var line in UncountedLines())
            {
                var onHand = onHandByVariant.GetValueOrDefault(line.VariantId);
                if (Scope == CountScope.Full && onHand == 0)
                {
                    continue;
                }

                line.FillZero(onHand, by, now);
            }
        }

        Status = CountStatus.Submitted;
        Uncounted = policy;
        SubmittedBy = by;
        SubmittedAt = now;
        return Result.Success();
    }

    /// <summary>Returns a SUBMITTED count to OPEN; the zeros the ZERO policy filled in become uncounted again.</summary>
    /// <returns>Success, or COUNT_NOT_EDITABLE when the count is not SUBMITTED.</returns>
    public Result Reopen()
    {
        if (Status != CountStatus.Submitted)
        {
            return StockCountErrors.NotEditable("reopen", Status);
        }

        foreach (var line in _lines.Where(candidate => candidate.IsZeroFilled))
        {
            line.ClearZeroFill();
        }

        Status = CountStatus.Open;
        Uncounted = null;
        SubmittedBy = null;
        SubmittedAt = null;
        return Result.Success();
    }

    /// <summary>Abandons an OPEN or SUBMITTED count without touching the stock.</summary>
    /// <param name="now">Current instant.</param>
    /// <returns>Success, or COUNT_NOT_EDITABLE when the count is already final.</returns>
    public Result Cancel(DateTimeOffset now)
    {
        if (Status is not (CountStatus.Open or CountStatus.Submitted))
        {
            return StockCountErrors.NotEditable("cancel", Status);
        }

        Status = CountStatus.Cancelled;
        CancelledAt = now;
        return Result.Success();
    }

    /// <summary>Confirms the count atomically with its movements (INV-04 RN-9): records the difference, cost and movement of every counted line.</summary>
    /// <param name="postedBy">User that posts the count.</param>
    /// <param name="approvedBy">User that approved the posting, when the threshold required it.</param>
    /// <param name="now">Current instant.</param>
    /// <param name="movements">Unit cost and movement id per line id, for the lines that wrote a movement.</param>
    /// <returns>Success, or COUNT_NOT_EDITABLE when the count is not SUBMITTED.</returns>
    public Result Post(Guid? postedBy, Guid? approvedBy, DateTimeOffset now, IReadOnlyDictionary<Guid, (decimal UnitCost, Guid MovementId)> movements)
    {
        if (Status != CountStatus.Submitted)
        {
            return StockCountErrors.NotEditable("post", Status);
        }

        foreach (var line in _lines.Where(candidate => candidate.CountedQuantity is not null))
        {
            var difference = line.EffectiveDifference ?? 0m;
            if (movements.TryGetValue(line.Id, out var movement))
            {
                line.RecordPosted(difference, movement.UnitCost, movement.MovementId);
            }
            else
            {
                line.RecordPosted(difference, null, null);
            }
        }

        Status = CountStatus.Posted;
        PostedBy = postedBy;
        PostedAt = now;
        ApprovedBy = approvedBy;
        return Result.Success();
    }
}
