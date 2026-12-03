// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Domain;

/// <summary>
/// Goods receipt (COM-03): a DRAFT that becomes POSTED once, when the goods enter the stock. It is linked to an approved purchase order, or it is direct. A posted
/// receipt is never edited or reverted (corrections are stock adjustments).
/// </summary>
public sealed class GoodsReceipt : AggregateRoot<Guid>
{
    /// <summary>The largest number of lines of a receipt.</summary>
    public const int MaxLines = 500;

    /// <summary>The longest supplier invoice number.</summary>
    public const int MaxInvoiceNumber = 40;

    /// <summary>The longest note.</summary>
    public const int MaxNote = 500;

    private readonly List<GoodsReceiptLine> _lines = [];

    /// <summary>Required by Entity Framework Core.</summary>
    private GoodsReceipt()
    {
    }

    /// <summary>Gets the sequential number.</summary>
    public long Number { get; private set; }

    /// <summary>Gets the supplier.</summary>
    public Guid SupplierId { get; private set; }

    /// <summary>Gets the branch that receives the goods.</summary>
    public Guid BranchId { get; private set; }

    /// <summary>Gets the purchase order it receives, or null for a direct receipt.</summary>
    public Guid? PurchaseOrderId { get; private set; }

    /// <summary>Gets the lifecycle status.</summary>
    public ReceiptStatus Status { get; private set; }

    /// <summary>Gets the number of the supplier's invoice, if any.</summary>
    public string? SupplierInvoiceNumber { get; private set; }

    /// <summary>Gets the instant the goods arrived.</summary>
    public DateTimeOffset ReceivedAt { get; private set; }

    /// <summary>Gets the note, if any.</summary>
    public string? Note { get; private set; }

    /// <summary>Gets the total: the sum of quantity times unit cost, rounded to the currency.</summary>
    public decimal Total { get; private set; }

    /// <summary>Gets the user that posted the receipt.</summary>
    public Guid? PostedBy { get; private set; }

    /// <summary>Gets the instant the receipt was posted.</summary>
    public DateTimeOffset? PostedAt { get; private set; }

    /// <summary>Gets the user that authorized an over-receipt (a supervisor of an override, or the poster), if the receipt took more than was pending.</summary>
    public Guid? AuthorizedBy { get; private set; }

    /// <summary>Gets the instant the receipt was cancelled.</summary>
    public DateTimeOffset? CancelledAt { get; private set; }

    /// <summary>Gets the lines of the receipt.</summary>
    public IReadOnlyList<GoodsReceiptLine> Lines => _lines;

    /// <summary>Formats a receipt number for display (<c>GR-000042</c>).</summary>
    /// <param name="number">The sequential number.</param>
    /// <returns>The display code.</returns>
    public static string Format(long number) => $"GR-{number:D6}";

    /// <summary>Creates a DRAFT receipt against a purchase order: supplier and branch come from the order and a missing cost is the order's (COM-03 RN-2).</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="number">Sequential number.</param>
    /// <param name="order">The order; it must be APPROVED or PARTIALLY_RECEIVED.</param>
    /// <param name="supplierInvoiceNumber">Number of the supplier's invoice.</param>
    /// <param name="receivedAt">Instant the goods arrived.</param>
    /// <param name="note">Free-text note.</param>
    /// <param name="lines">Lines received.</param>
    /// <param name="minorUnits">Decimals of the currency.</param>
    /// <param name="mode">Rounding mode of the business.</param>
    /// <returns>The receipt, or the first failure (PO_NOT_RECEIVABLE or a validation failure).</returns>
    public static Result<GoodsReceipt> CreateForOrder(
        Guid id,
        long number,
        PurchaseOrder order,
        string? supplierInvoiceNumber,
        DateTimeOffset receivedAt,
        string? note,
        IReadOnlyList<OrderReceiptLineDraft> lines,
        int minorUnits,
        RoundingMode mode)
    {
        if (!order.IsReceivable)
        {
            return PurchaseOrderErrors.NotReceivable(order.Status);
        }

        var header = ValidateHeader(supplierInvoiceNumber, note);
        if (header.IsFailure)
        {
            return header.Error;
        }

        var resolved = ResolveOrderLines(order, lines);
        if (resolved.IsFailure)
        {
            return resolved.Error;
        }

        var receipt = new GoodsReceipt
        {
            Id = id,
            Number = number,
            SupplierId = order.SupplierId,
            BranchId = order.BranchId,
            PurchaseOrderId = order.Id,
            Status = ReceiptStatus.Draft,
            SupplierInvoiceNumber = header.Value.Invoice,
            ReceivedAt = receivedAt,
            Note = header.Value.Note,
        };
        receipt.SetLines(resolved.Value, minorUnits, mode);
        return receipt;
    }

    /// <summary>Creates a DRAFT receipt without a purchase order (COM-03 RN-3).</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="number">Sequential number.</param>
    /// <param name="supplierId">Supplier.</param>
    /// <param name="branchId">Branch that receives the goods.</param>
    /// <param name="supplierInvoiceNumber">Number of the supplier's invoice.</param>
    /// <param name="receivedAt">Instant the goods arrived.</param>
    /// <param name="note">Free-text note.</param>
    /// <param name="lines">Lines received.</param>
    /// <param name="minorUnits">Decimals of the currency.</param>
    /// <param name="mode">Rounding mode of the business.</param>
    /// <returns>The receipt, or the first validation failure.</returns>
    public static Result<GoodsReceipt> CreateDirect(
        Guid id,
        long number,
        Guid supplierId,
        Guid branchId,
        string? supplierInvoiceNumber,
        DateTimeOffset receivedAt,
        string? note,
        IReadOnlyList<ReceiptLineDraft> lines,
        int minorUnits,
        RoundingMode mode)
    {
        var header = ValidateHeader(supplierInvoiceNumber, note);
        if (header.IsFailure)
        {
            return header.Error;
        }

        var valid = ValidateDirectLines(lines);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        var receipt = new GoodsReceipt
        {
            Id = id,
            Number = number,
            SupplierId = supplierId,
            BranchId = branchId,
            Status = ReceiptStatus.Draft,
            SupplierInvoiceNumber = header.Value.Invoice,
            ReceivedAt = receivedAt,
            Note = header.Value.Note,
        };
        receipt.SetLines([.. lines.Select(line => (default(Guid?), line.VariantId, line.Quantity, line.UnitCost))], minorUnits, mode);
        return receipt;
    }

    /// <summary>Replaces the lines of a DRAFT receipt that has an order.</summary>
    /// <param name="order">The order of the receipt.</param>
    /// <param name="lines">The new lines.</param>
    /// <param name="minorUnits">Decimals of the currency.</param>
    /// <param name="mode">Rounding mode of the business.</param>
    /// <param name="now">Current instant (it marks the receipt as changed, which advances its version).</param>
    /// <returns>Success, RECEIPT_NOT_EDITABLE when it is not a DRAFT, or a validation failure.</returns>
    public Result ReplaceOrderLines(PurchaseOrder order, IReadOnlyList<OrderReceiptLineDraft> lines, int minorUnits, RoundingMode mode, DateTimeOffset now)
    {
        if (Status != ReceiptStatus.Draft)
        {
            return GoodsReceiptErrors.NotEditable("change the lines of", Status);
        }

        var resolved = ResolveOrderLines(order, lines);
        if (resolved.IsFailure)
        {
            return resolved.Error;
        }

        _lines.Clear();
        SetLines(resolved.Value, minorUnits, mode);
        UpdatedAt = now;
        return Result.Success();
    }

    /// <summary>Replaces the lines of a DRAFT receipt without an order.</summary>
    /// <param name="lines">The new lines.</param>
    /// <param name="minorUnits">Decimals of the currency.</param>
    /// <param name="mode">Rounding mode of the business.</param>
    /// <param name="now">Current instant (it marks the receipt as changed, which advances its version).</param>
    /// <returns>Success, RECEIPT_NOT_EDITABLE when it is not a DRAFT, or a validation failure.</returns>
    public Result ReplaceDirectLines(IReadOnlyList<ReceiptLineDraft> lines, int minorUnits, RoundingMode mode, DateTimeOffset now)
    {
        if (Status != ReceiptStatus.Draft)
        {
            return GoodsReceiptErrors.NotEditable("change the lines of", Status);
        }

        var valid = ValidateDirectLines(lines);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        _lines.Clear();
        SetLines([.. lines.Select(line => (default(Guid?), line.VariantId, line.Quantity, line.UnitCost))], minorUnits, mode);
        UpdatedAt = now;
        return Result.Success();
    }

    /// <summary>The lines that actually bring goods (quantity above zero), as (order line, quantity) pairs for the purchase order.</summary>
    /// <returns>The received quantity per order line; empty for a direct receipt.</returns>
    public IReadOnlyList<(Guid PoLineId, decimal Quantity)> OrderQuantities() =>
        [.. _lines.Where(line => line is { PoLineId: not null, Quantity: > 0 }).Select(line => (line.PoLineId!.Value, line.Quantity))];

    /// <summary>The lines that bring goods (quantity above zero).</summary>
    /// <returns>The lines with a quantity above zero.</returns>
    public IReadOnlyList<GoodsReceiptLine> ReceivedLines() => [.. _lines.Where(line => line.Quantity > 0)];

    /// <summary>Marks the receipt as posted; the stock entries and the order update are done by the caller in the same transaction.</summary>
    /// <param name="by">User that posts.</param>
    /// <param name="authorizedBy">User that authorized an over-receipt, if there was one.</param>
    /// <param name="now">Current instant.</param>
    /// <returns>Success, RECEIPT_NOT_EDITABLE when it is not a DRAFT, or a validation failure when nothing was received.</returns>
    public Result Post(Guid? by, Guid? authorizedBy, DateTimeOffset now)
    {
        if (Status != ReceiptStatus.Draft)
        {
            return GoodsReceiptErrors.NotEditable("post", Status);
        }

        if (_lines.All(line => line.Quantity == 0))
        {
            return GoodsReceiptErrors.NothingReceived();
        }

        Status = ReceiptStatus.Posted;
        PostedBy = by;
        PostedAt = now;
        AuthorizedBy = authorizedBy;
        return Result.Success();
    }

    /// <summary>Abandons a DRAFT receipt.</summary>
    /// <param name="now">Current instant.</param>
    /// <returns>Success, or RECEIPT_NOT_EDITABLE when it is not a DRAFT.</returns>
    public Result Cancel(DateTimeOffset now)
    {
        if (Status != ReceiptStatus.Draft)
        {
            return GoodsReceiptErrors.NotEditable("cancel", Status);
        }

        Status = ReceiptStatus.Cancelled;
        CancelledAt = now;
        return Result.Success();
    }

    private static Result<(string? Invoice, string? Note)> ValidateHeader(string? invoice, string? note)
    {
        var cleanInvoice = string.IsNullOrWhiteSpace(invoice) ? null : invoice.Trim();
        if (cleanInvoice?.Length > MaxInvoiceNumber)
        {
            return GoodsReceiptErrors.InvoiceNumberTooLong();
        }

        var cleanNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        return cleanNote?.Length > MaxNote ? GoodsReceiptErrors.NoteTooLong() : Result<(string?, string?)>.Success((cleanInvoice, cleanNote));
    }

    private static Result<List<(Guid? PoLineId, Guid VariantId, decimal Quantity, decimal UnitCost)>> ResolveOrderLines(PurchaseOrder order, IReadOnlyList<OrderReceiptLineDraft> lines)
    {
        if (lines.Count is 0 or > MaxLines)
        {
            return GoodsReceiptErrors.LinesOutOfRange(MaxLines);
        }

        var resolved = new List<(Guid? PoLineId, Guid VariantId, decimal Quantity, decimal UnitCost)>();
        var seen = new HashSet<Guid>();
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            if (line.PoLineId == Guid.Empty)
            {
                return GoodsReceiptErrors.PoLineRequired(index);
            }

            var orderLine = order.Lines.FirstOrDefault(candidate => candidate.Id == line.PoLineId);
            if (orderLine is null)
            {
                return GoodsReceiptErrors.UnknownOrderLine(line.PoLineId);
            }

            if (!seen.Add(line.PoLineId))
            {
                return GoodsReceiptErrors.LineRepeated(index);
            }

            var check = CheckAmounts(index, line.Quantity, line.UnitCost ?? orderLine.UnitCost);
            if (check.IsFailure)
            {
                return check.Error;
            }

            resolved.Add((line.PoLineId, orderLine.VariantId, line.Quantity, line.UnitCost ?? orderLine.UnitCost));
        }

        return resolved;
    }

    private static Result ValidateDirectLines(IReadOnlyList<ReceiptLineDraft> lines)
    {
        if (lines.Count is 0 or > MaxLines)
        {
            return GoodsReceiptErrors.LinesOutOfRange(MaxLines);
        }

        var seen = new HashSet<Guid>();
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            if (line.VariantId == Guid.Empty)
            {
                return GoodsReceiptErrors.VariantRequired(index);
            }

            if (!seen.Add(line.VariantId))
            {
                return GoodsReceiptErrors.LineRepeated(index);
            }

            var check = CheckAmounts(index, line.Quantity, line.UnitCost);
            if (check.IsFailure)
            {
                return check;
            }
        }

        return Result.Success();
    }

    private static Result CheckAmounts(int index, decimal quantity, decimal unitCost)
    {
        if (quantity < 0 || decimal.Round(quantity, 3) != quantity)
        {
            return GoodsReceiptErrors.InvalidQuantity(index);
        }

        return unitCost < 0 || decimal.Round(unitCost, 4) != unitCost ? GoodsReceiptErrors.InvalidCost(index) : Result.Success();
    }

    private void SetLines(IReadOnlyList<(Guid? PoLineId, Guid VariantId, decimal Quantity, decimal UnitCost)> lines, int minorUnits, RoundingMode mode)
    {
        foreach (var line in lines)
        {
            _lines.Add(GoodsReceiptLine.Create(Id, _lines.Count + 1, line.PoLineId, line.VariantId, line.Quantity, line.UnitCost));
        }

        Total = PurchaseOrder.TotalOf(lines.Select(line => (line.Quantity, line.UnitCost)), minorUnits, mode);
    }
}
