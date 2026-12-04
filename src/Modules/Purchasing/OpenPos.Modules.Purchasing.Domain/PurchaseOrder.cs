// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Domain;

/// <summary>
/// Purchase order (COM-02): DRAFT until approved, then APPROVED, PARTIALLY_RECEIVED and RECEIVED as goods receipts are posted. It can be cancelled while
/// nothing was received, or closed by hand with goods still pending.
/// </summary>
public sealed class PurchaseOrder : AggregateRoot<Guid>
{
    /// <summary>The largest number of lines of an order.</summary>
    public const int MaxLines = 500;

    /// <summary>The longest note.</summary>
    public const int MaxNote = 500;

    private readonly List<PurchaseOrderLine> _lines = [];

    /// <summary>Required by Entity Framework Core.</summary>
    private PurchaseOrder()
    {
    }

    /// <summary>Gets the sequential number.</summary>
    public long Number { get; private set; }

    /// <summary>Gets the supplier.</summary>
    public Guid SupplierId { get; private set; }

    /// <summary>Gets the destination branch.</summary>
    public Guid BranchId { get; private set; }

    /// <summary>Gets the lifecycle status.</summary>
    public PurchaseOrderStatus Status { get; private set; }

    /// <summary>Gets the expected delivery date, if any.</summary>
    public DateOnly? ExpectedAt { get; private set; }

    /// <summary>Gets the note, if any.</summary>
    public string? Note { get; private set; }

    /// <summary>Gets the ISO 4217 base currency the order is expressed in.</summary>
    public string Currency { get; private set; } = string.Empty;

    /// <summary>Gets the subtotal: the sum of quantity times unit cost, rounded to the currency.</summary>
    public decimal Subtotal { get; private set; }

    /// <summary>Gets the user that approved the order.</summary>
    public Guid? ApprovedBy { get; private set; }

    /// <summary>Gets the instant the order was approved.</summary>
    public DateTimeOffset? ApprovedAt { get; private set; }

    /// <summary>Gets the user that closed the order.</summary>
    public Guid? ClosedBy { get; private set; }

    /// <summary>Gets the instant the order was closed by hand.</summary>
    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>Gets the instant the order was cancelled.</summary>
    public DateTimeOffset? CancelledAt { get; private set; }

    /// <summary>Gets the lines of the order.</summary>
    public IReadOnlyList<PurchaseOrderLine> Lines => _lines;

    /// <summary>Gets a value indicating whether goods receipts can still be posted against the order.</summary>
    public bool IsReceivable => Status is PurchaseOrderStatus.Approved or PurchaseOrderStatus.PartiallyReceived;

    /// <summary>Formats an order number for display (<c>PO-000042</c>).</summary>
    /// <param name="number">The sequential number.</param>
    /// <returns>The display code.</returns>
    public static string Format(long number) => $"PO-{number:D6}";

    /// <summary>The subtotal of some lines: Σ quantity × unit cost, rounded once to the currency (COM-02 RN-2).</summary>
    /// <param name="lines">Quantity and unit cost of each line.</param>
    /// <param name="minorUnits">Decimals of the currency.</param>
    /// <param name="mode">Rounding mode of the business.</param>
    /// <returns>The rounded total.</returns>
    public static decimal TotalOf(IEnumerable<(decimal Quantity, decimal UnitCost)> lines, int minorUnits, RoundingMode mode) =>
        Rounding.Round(lines.Sum(line => line.Quantity * line.UnitCost), minorUnits, mode);

    /// <summary>Creates a DRAFT order.</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="number">Sequential number.</param>
    /// <param name="supplierId">Supplier.</param>
    /// <param name="branchId">Destination branch.</param>
    /// <param name="expectedAt">Expected delivery date.</param>
    /// <param name="note">Free-text note.</param>
    /// <param name="currency">Base currency code.</param>
    /// <param name="minorUnits">Decimals of the currency.</param>
    /// <param name="mode">Rounding mode of the business.</param>
    /// <param name="lines">Lines of the order.</param>
    /// <returns>The order, or the first validation failure.</returns>
    public static Result<PurchaseOrder> Create(
        Guid id,
        long number,
        Guid supplierId,
        Guid branchId,
        DateOnly? expectedAt,
        string? note,
        string currency,
        int minorUnits,
        RoundingMode mode,
        IReadOnlyList<PurchaseLineDraft> lines)
    {
        var checkedNote = CleanNote(note);
        if (checkedNote.IsFailure)
        {
            return checkedNote.Error;
        }

        var valid = ValidateLines(lines);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        var order = new PurchaseOrder
        {
            Id = id,
            Number = number,
            SupplierId = supplierId,
            BranchId = branchId,
            Status = PurchaseOrderStatus.Draft,
            ExpectedAt = expectedAt,
            Note = checkedNote.Value,
            Currency = currency,
        };
        order.SetLines(lines, minorUnits, mode);
        return order;
    }

    /// <summary>Changes the header of a DRAFT order; a null field stays, an empty note clears it.</summary>
    /// <param name="supplierId">New supplier, or null to keep it.</param>
    /// <param name="branchId">New destination branch, or null to keep it.</param>
    /// <param name="expectedAt">New expected date, or null to keep it.</param>
    /// <param name="note">New note, or null to keep it (empty clears it).</param>
    /// <param name="now">Current instant (it marks the order as changed, which advances its version).</param>
    /// <returns>Success, PO_NOT_EDITABLE when it is not a DRAFT, or a validation failure.</returns>
    public Result UpdateHeader(Guid? supplierId, Guid? branchId, DateOnly? expectedAt, string? note, DateTimeOffset now)
    {
        if (Status != PurchaseOrderStatus.Draft)
        {
            return PurchaseOrderErrors.NotEditable("edit", Status);
        }

        var checkedNote = note is null ? Result<string?>.Success(Note) : CleanNote(note);
        if (checkedNote.IsFailure)
        {
            return checkedNote.Error;
        }

        SupplierId = supplierId ?? SupplierId;
        BranchId = branchId ?? BranchId;
        ExpectedAt = expectedAt ?? ExpectedAt;
        Note = checkedNote.Value;
        UpdatedAt = now;
        return Result.Success();
    }

    /// <summary>Replaces the lines of a DRAFT order and recomputes the subtotal.</summary>
    /// <param name="lines">The new lines.</param>
    /// <param name="minorUnits">Decimals of the currency.</param>
    /// <param name="mode">Rounding mode of the business.</param>
    /// <param name="now">Current instant.</param>
    /// <returns>Success, PO_NOT_EDITABLE when it is not a DRAFT, or a validation failure.</returns>
    public Result ReplaceLines(IReadOnlyList<PurchaseLineDraft> lines, int minorUnits, RoundingMode mode, DateTimeOffset now)
    {
        if (Status != PurchaseOrderStatus.Draft)
        {
            return PurchaseOrderErrors.NotEditable("change the lines of", Status);
        }

        var valid = ValidateLines(lines);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        _lines.Clear();
        SetLines(lines, minorUnits, mode);
        UpdatedAt = now;
        return Result.Success();
    }

    /// <summary>Approves a DRAFT order (COM-02 RN-3).</summary>
    /// <param name="by">User that approves.</param>
    /// <param name="now">Current instant.</param>
    /// <returns>Success, or PO_NOT_EDITABLE when it is not a DRAFT.</returns>
    public Result Approve(Guid? by, DateTimeOffset now)
    {
        if (Status != PurchaseOrderStatus.Draft)
        {
            return PurchaseOrderErrors.NotEditable("approve", Status);
        }

        Status = PurchaseOrderStatus.Approved;
        ApprovedBy = by;
        ApprovedAt = now;
        return Result.Success();
    }

    /// <summary>Cancels a DRAFT or APPROVED order that received nothing.</summary>
    /// <param name="now">Current instant.</param>
    /// <returns>Success, or PO_NOT_EDITABLE for any other status or when goods were received.</returns>
    public Result Cancel(DateTimeOffset now)
    {
        if (Status is not (PurchaseOrderStatus.Draft or PurchaseOrderStatus.Approved))
        {
            return PurchaseOrderErrors.NotEditable("cancel", Status);
        }

        if (_lines.Any(line => line.QuantityReceived > 0))
        {
            return PurchaseOrderErrors.HasReceipts();
        }

        Status = PurchaseOrderStatus.Cancelled;
        CancelledAt = now;
        return Result.Success();
    }

    /// <summary>Closes by hand what is still pending of an APPROVED or PARTIALLY_RECEIVED order.</summary>
    /// <param name="by">User that closes.</param>
    /// <param name="now">Current instant.</param>
    /// <returns>Success, or PO_NOT_EDITABLE for any other status.</returns>
    public Result Close(Guid? by, DateTimeOffset now)
    {
        if (!IsReceivable)
        {
            return PurchaseOrderErrors.NotEditable("close", Status);
        }

        Status = PurchaseOrderStatus.Closed;
        ClosedBy = by;
        ClosedAt = now;
        return Result.Success();
    }

    /// <summary>
    /// Compares what a receipt brings with what is pending (COM-03 RN-2 and RN-4): the order must be receivable and the lines must belong to it.
    /// A quantity above the pending one is reported, not rejected: the caller decides whether the receiver may over-receive.
    /// </summary>
    /// <param name="quantities">The quantity of the receipt per order line (several entries of a line are added up).</param>
    /// <returns>The lines taken above their pending quantity (possibly none), PO_NOT_RECEIVABLE, or a validation failure for a line that is not of the order.</returns>
    public Result<IReadOnlyList<OverReceiptLine>> CheckReceipt(IEnumerable<(Guid PoLineId, decimal Quantity)> quantities)
    {
        if (!IsReceivable)
        {
            return PurchaseOrderErrors.NotReceivable(Status);
        }

        var over = new List<OverReceiptLine>();
        foreach (var group in quantities.GroupBy(entry => entry.PoLineId))
        {
            var line = _lines.FirstOrDefault(candidate => candidate.Id == group.Key);
            if (line is null)
            {
                return GoodsReceiptErrors.UnknownOrderLine(group.Key);
            }

            var received = group.Sum(entry => entry.Quantity);
            if (received > line.Pending)
            {
                over.Add(new OverReceiptLine(line.Id, line.VariantId, line.Pending, received, received - line.Pending));
            }
        }

        return Result<IReadOnlyList<OverReceiptLine>>.Success(over);
    }

    /// <summary>Adds the quantities of a posted receipt to the lines and moves the order to PARTIALLY_RECEIVED or RECEIVED (COM-02 RN-4).</summary>
    /// <param name="quantities">The quantity received per order line.</param>
    /// <returns>Success, or PO_NOT_RECEIVABLE when the order cannot receive goods.</returns>
    public Result ApplyReceipt(IEnumerable<(Guid PoLineId, decimal Quantity)> quantities)
    {
        if (!IsReceivable)
        {
            return PurchaseOrderErrors.NotReceivable(Status);
        }

        foreach (var entry in quantities.Where(entry => entry.Quantity > 0))
        {
            _lines.First(line => line.Id == entry.PoLineId).Receive(entry.Quantity);
        }

        Status = _lines.All(line => line.Pending == 0m) ? PurchaseOrderStatus.Received : PurchaseOrderStatus.PartiallyReceived;
        return Result.Success();
    }

    private static Result<string?> CleanNote(string? note)
    {
        var trimmed = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        return trimmed?.Length > MaxNote ? PurchaseOrderErrors.NoteTooLong() : Result<string?>.Success(trimmed);
    }

    private static Result ValidateLines(IReadOnlyList<PurchaseLineDraft> lines)
    {
        if (lines.Count is 0 or > MaxLines)
        {
            return PurchaseOrderErrors.LinesOutOfRange(MaxLines);
        }

        var seen = new HashSet<Guid>();
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            if (line.VariantId == Guid.Empty)
            {
                return PurchaseOrderErrors.VariantRequired(index);
            }

            if (!seen.Add(line.VariantId))
            {
                return PurchaseOrderErrors.VariantRepeated(index);
            }

            if (line.QuantityOrdered <= 0 || decimal.Round(line.QuantityOrdered, 3) != line.QuantityOrdered)
            {
                return PurchaseOrderErrors.InvalidQuantity(index);
            }

            if (line.UnitCost < 0 || decimal.Round(line.UnitCost, 4) != line.UnitCost)
            {
                return PurchaseOrderErrors.InvalidCost(index);
            }
        }

        return Result.Success();
    }

    private void SetLines(IReadOnlyList<PurchaseLineDraft> drafts, int minorUnits, RoundingMode mode)
    {
        foreach (var draft in drafts)
        {
            _lines.Add(PurchaseOrderLine.Create(Id, _lines.Count + 1, draft));
        }

        Subtotal = TotalOf(drafts.Select(draft => (draft.QuantityOrdered, draft.UnitCost)), minorUnits, mode);
    }
}
