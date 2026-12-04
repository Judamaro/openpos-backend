// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>
/// Stock transfer between two branches (INV-05): DRAFT until dispatched (stock leaves the origin at its average cost), then DISPATCHED until the
/// destination receives it, once, possibly with shortfalls. A dispatch is never cancelled; it is returned with another transfer.
/// </summary>
public sealed class StockTransfer : AggregateRoot<Guid>
{
    /// <summary>The largest number of lines of a transfer.</summary>
    public const int MaxLines = 500;

    private readonly List<StockTransferLine> _lines = [];

    /// <summary>Required by Entity Framework Core.</summary>
    private StockTransfer()
    {
    }

    /// <summary>Gets the sequential number of the transfer.</summary>
    public long Number { get; private set; }

    /// <summary>Gets the branch the stock leaves.</summary>
    public Guid FromBranchId { get; private set; }

    /// <summary>Gets the branch the stock goes to.</summary>
    public Guid ToBranchId { get; private set; }

    /// <summary>Gets the lifecycle status.</summary>
    public TransferStatus Status { get; private set; }

    /// <summary>Gets the free-text note, if any.</summary>
    public string? Note { get; private set; }

    /// <summary>Gets a value indicating whether the destination received less than was sent.</summary>
    public bool HasDiscrepancy { get; private set; }

    /// <summary>Gets the user that dispatched the transfer.</summary>
    public Guid? DispatchedBy { get; private set; }

    /// <summary>Gets the instant the transfer was dispatched.</summary>
    public DateTimeOffset? DispatchedAt { get; private set; }

    /// <summary>Gets the user that received the transfer.</summary>
    public Guid? ReceivedBy { get; private set; }

    /// <summary>Gets the instant the transfer was received.</summary>
    public DateTimeOffset? ReceivedAt { get; private set; }

    /// <summary>Gets the instant the transfer was cancelled.</summary>
    public DateTimeOffset? CancelledAt { get; private set; }

    /// <summary>Gets the lines of the transfer.</summary>
    public IReadOnlyList<StockTransferLine> Lines => _lines;

    /// <summary>Formats a transfer number for display (<c>TRF-000042</c>).</summary>
    /// <param name="number">The sequential number.</param>
    /// <returns>The display code.</returns>
    public static string Format(long number) => $"TRF-{number:D6}";

    /// <summary>Creates a DRAFT transfer; repeated variants are merged into one line.</summary>
    /// <param name="id">Identifier of the transfer.</param>
    /// <param name="number">Sequential number.</param>
    /// <param name="fromBranchId">Origin branch.</param>
    /// <param name="toBranchId">Destination branch.</param>
    /// <param name="note">Free-text note.</param>
    /// <param name="lines">Drafts of the lines.</param>
    /// <returns>The transfer, or the first validation failure.</returns>
    public static Result<StockTransfer> Create(Guid id, long number, Guid fromBranchId, Guid toBranchId, string? note, IReadOnlyList<TransferLineDraft> lines)
    {
        if (fromBranchId == toBranchId)
        {
            return StockTransferErrors.SameBranch();
        }

        var merged = Merge(lines);
        if (merged.IsFailure)
        {
            return merged.Error;
        }

        var transfer = new StockTransfer
        {
            Id = id,
            Number = number,
            FromBranchId = fromBranchId,
            ToBranchId = toBranchId,
            Status = TransferStatus.Draft,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
        };
        transfer.SetLines(merged.Value);
        return transfer;
    }

    /// <summary>Replaces the lines of a DRAFT transfer.</summary>
    /// <param name="lines">Drafts of the new lines.</param>
    /// <param name="now">Current instant (it marks the transfer as changed, which advances its version).</param>
    /// <returns>Success, TRANSFER_NOT_EDITABLE when it is not a DRAFT, or a validation failure.</returns>
    public Result ReplaceLines(IReadOnlyList<TransferLineDraft> lines, DateTimeOffset now)
    {
        if (Status != TransferStatus.Draft)
        {
            return StockTransferErrors.NotEditable("change the lines of", Status);
        }

        var merged = Merge(lines);
        if (merged.IsFailure)
        {
            return merged.Error;
        }

        _lines.Clear();
        SetLines(merged.Value);
        UpdatedAt = now;
        return Result.Success();
    }

    /// <summary>Marks the transfer as dispatched, storing the cost at which each line left the origin (INV-05 RN-3).</summary>
    /// <param name="by">User that dispatches.</param>
    /// <param name="now">Current instant.</param>
    /// <param name="costs">The exit cost per line id.</param>
    /// <returns>Success, or TRANSFER_NOT_EDITABLE when it is not a DRAFT.</returns>
    public Result Dispatch(Guid? by, DateTimeOffset now, IReadOnlyDictionary<Guid, decimal> costs)
    {
        if (Status != TransferStatus.Draft)
        {
            return StockTransferErrors.NotEditable("dispatch", Status);
        }

        foreach (var line in _lines)
        {
            line.RecordDispatch(costs.GetValueOrDefault(line.Id));
        }

        Status = TransferStatus.Dispatched;
        DispatchedBy = by;
        DispatchedAt = now;
        return Result.Success();
    }

    /// <summary>Works out what each line received (INV-05 RN-4): omitted lines are received in full; each quantity is between zero and what was sent.</summary>
    /// <param name="receipts">What the destination reports.</param>
    /// <returns>The received quantity per line id, or the first failure (TRANSFER_NOT_EDITABLE, INVALID_QUANTITY, TRANSFER_OVER_RECEIPT, unknown line).</returns>
    public Result<IReadOnlyDictionary<Guid, decimal>> PlanReceipt(IReadOnlyList<TransferReceiptDraft> receipts)
    {
        if (Status != TransferStatus.Dispatched)
        {
            return StockTransferErrors.NotEditable("receive", Status);
        }

        var quantities = _lines.ToDictionary(line => line.Id, line => line.QuantitySent);
        var named = new HashSet<Guid>();
        for (var index = 0; index < receipts.Count; index++)
        {
            var receipt = receipts[index];
            var line = _lines.FirstOrDefault(candidate => candidate.Id == receipt.LineId);
            if (line is null || !named.Add(receipt.LineId))
            {
                return StockTransferErrors.UnknownLine(index);
            }

            if (receipt.QuantityReceived < 0 || decimal.Round(receipt.QuantityReceived, 3) != receipt.QuantityReceived)
            {
                return StockTransferErrors.InvalidReceivedQuantity(index);
            }

            if (receipt.QuantityReceived > line.QuantitySent)
            {
                return StockTransferErrors.OverReceipt(index, line.QuantitySent, receipt.QuantityReceived);
            }

            quantities[line.Id] = receipt.QuantityReceived;
        }

        return Result<IReadOnlyDictionary<Guid, decimal>>.Success(quantities);
    }

    /// <summary>Completes the transfer with the quantities of <see cref="PlanReceipt"/>; any shortfall marks it with a discrepancy (INV-05 RN-5).</summary>
    /// <param name="by">User that receives.</param>
    /// <param name="now">Current instant.</param>
    /// <param name="quantities">The received quantity per line id.</param>
    /// <returns>Success, or TRANSFER_NOT_EDITABLE when it is not DISPATCHED.</returns>
    public Result Receive(Guid? by, DateTimeOffset now, IReadOnlyDictionary<Guid, decimal> quantities)
    {
        if (Status != TransferStatus.Dispatched)
        {
            return StockTransferErrors.NotEditable("receive", Status);
        }

        foreach (var line in _lines)
        {
            line.RecordReceipt(quantities.GetValueOrDefault(line.Id, line.QuantitySent));
        }

        HasDiscrepancy = _lines.Any(line => line.QuantityShort > 0);
        Status = TransferStatus.Received;
        ReceivedBy = by;
        ReceivedAt = now;
        return Result.Success();
    }

    /// <summary>Abandons a DRAFT transfer.</summary>
    /// <param name="now">Current instant.</param>
    /// <returns>Success, or TRANSFER_NOT_EDITABLE when it is not a DRAFT (a dispatch is returned with another transfer).</returns>
    public Result Cancel(DateTimeOffset now)
    {
        if (Status != TransferStatus.Draft)
        {
            return StockTransferErrors.NotEditable("cancel", Status);
        }

        Status = TransferStatus.Cancelled;
        CancelledAt = now;
        return Result.Success();
    }

    private static Result<List<TransferLineDraft>> Merge(IReadOnlyList<TransferLineDraft> lines)
    {
        if (lines.Count is 0 or > MaxLines)
        {
            return StockTransferErrors.LinesOutOfRange(MaxLines);
        }

        var merged = new List<TransferLineDraft>();
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            if (line.VariantId == Guid.Empty)
            {
                return StockTransferErrors.VariantRequired(index);
            }

            if (line.Quantity <= 0 || decimal.Round(line.Quantity, 3) != line.Quantity)
            {
                return StockTransferErrors.InvalidLineQuantity(index);
            }

            var existing = merged.FindIndex(candidate => candidate.VariantId == line.VariantId);
            if (existing >= 0)
            {
                merged[existing] = merged[existing] with { Quantity = merged[existing].Quantity + line.Quantity };
            }
            else
            {
                merged.Add(line);
            }
        }

        return merged;
    }

    private void SetLines(IEnumerable<TransferLineDraft> drafts)
    {
        foreach (var draft in drafts)
        {
            _lines.Add(StockTransferLine.Create(Id, _lines.Count + 1, draft.VariantId, draft.Quantity));
        }
    }
}
