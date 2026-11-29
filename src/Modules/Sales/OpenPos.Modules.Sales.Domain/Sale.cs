// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain;

/// <summary>Where and by whom a sale is created, and the business settings it is priced with (all snapshotted into the sale).</summary>
/// <param name="Id">The id.</param>
/// <param name="BranchId">The branch identifier.</param>
/// <param name="RegisterId">The register identifier.</param>
/// <param name="TerminalId">The terminal identifier.</param>
/// <param name="CashSessionId">The cash session identifier.</param>
/// <param name="CashierId">The cashier identifier.</param>
/// <param name="CustomerId">The customer identifier.</param>
/// <param name="Currency">The currency.</param>
/// <param name="MinorUnits">The minor units.</param>
/// <param name="RoundingMode">The rounding mode.</param>
/// <param name="PricesIncludeTax">The prices include tax.</param>
/// <param name="OfflineOrigin">The offline origin.</param>
/// <param name="ClientCreatedAt">The client created at.</param>
public sealed record NewSale(
    Guid? Id,
    Guid BranchId,
    Guid RegisterId,
    Guid TerminalId,
    Guid CashSessionId,
    Guid CashierId,
    Guid CustomerId,
    string Currency,
    int MinorUnits,
    RoundingMode RoundingMode,
    bool PricesIncludeTax,
    bool OfflineOrigin = false,
    DateTimeOffset? ClientCreatedAt = null);

/// <summary>
/// The sale aggregate (spec section 4). The cart lives on the server: every mutation re-runs the pricing engine, so the totals of the
/// aggregate are always the engine's output for its lines. Only DRAFT sales can be edited (SALE_NOT_EDITABLE).
/// </summary>
/// <remarks>
/// For the payment phase (F5b): <see cref="Complete"/> closes the sale with the numbers the payment produced, <see cref="Reprice"/> re-resolves
/// the taxes at the instant the sale is issued, and <see cref="Void"/> reverses a completed one. Amounts payable are <see cref="Total"/> plus the
/// cash rounding adjustment (<see cref="CashRounding"/>), which is stored apart.
/// </remarks>
public sealed class Sale : AggregateRoot<Guid>
{
    /// <summary>A DRAFT without activity for longer than this is purged (POS-01 RN-7).</summary>
    public static readonly TimeSpan DraftExpiry = TimeSpan.FromHours(24);

    private readonly List<SaleLine> _lines = [];
    private readonly List<Payment> _payments = [];

    /// <summary>Required by Entity Framework Core.</summary>
    private Sale()
    {
    }

    /// <summary>Gets the branch identifier.</summary>
    public Guid BranchId { get; private set; }

    /// <summary>Gets the register identifier.</summary>
    public Guid RegisterId { get; private set; }

    /// <summary>Gets the terminal identifier.</summary>
    public Guid TerminalId { get; private set; }

    /// <summary>Gets the cash session identifier.</summary>
    public Guid CashSessionId { get; private set; }

    /// <summary>Gets the cashier identifier.</summary>
    public Guid CashierId { get; private set; }

    /// <summary>Gets the customer identifier.</summary>
    public Guid CustomerId { get; private set; }

    /// <summary>Gets the status.</summary>
    public SaleStatus Status { get; private set; }

    /// <summary>Consecutive legible number, null until the sale completes.</summary>
    public string? TicketNumber { get; private set; }

    /// <summary>Gets the prices include tax snapshot.</summary>
    public bool PricesIncludeTaxSnapshot { get; private set; }

    /// <summary>Gets the currency.</summary>
    public string Currency { get; private set; } = string.Empty;

    /// <summary>Gets the minor units.</summary>
    public int MinorUnits { get; private set; }

    /// <summary>Gets the rounding mode snapshot.</summary>
    public RoundingMode RoundingModeSnapshot { get; private set; }

    /// <summary>Gets the subtotal.</summary>
    public decimal Subtotal { get; private set; }

    /// <summary>Gets the discount total.</summary>
    public decimal DiscountTotal { get; private set; }

    /// <summary>Gets the tax total.</summary>
    public decimal TaxTotal { get; private set; }

    /// <summary>Gets the total.</summary>
    public decimal Total { get; private set; }

    /// <summary>Cash rounding of the payment (PAG-02): stored apart, never part of the taxes. Set by <see cref="Complete"/>.</summary>
    public decimal RoundingAdjustment { get; private set; }

    /// <summary>Gets the paid total.</summary>
    public decimal PaidTotal { get; private set; }

    /// <summary>Gets the change total.</summary>
    public decimal ChangeTotal { get; private set; }

    /// <summary>Gets the note.</summary>
    public string? Note { get; private set; }

    /// <summary>Gets the offline origin.</summary>
    public bool OfflineOrigin { get; private set; }

    /// <summary>Gets the client created at.</summary>
    public DateTimeOffset? ClientCreatedAt { get; private set; }

    /// <summary>The instant the taxes are resolved at: creation for a draft, the completion instant once repriced.</summary>
    public DateTimeOffset IssuedAt { get; private set; }

    /// <summary>Gets the completed at.</summary>
    public DateTimeOffset? CompletedAt { get; private set; }

    /// <summary>Gets the voided at.</summary>
    public DateTimeOffset? VoidedAt { get; private set; }

    /// <summary>Gets the void reason.</summary>
    public string? VoidReason { get; private set; }

    /// <summary>Gets the void note.</summary>
    public string? VoidNote { get; private set; }

    /// <summary>Gets the voided by.</summary>
    public Guid? VoidedBy { get; private set; }

    /// <summary>The supervisor who authorized the void (POS-06), if an override was used.</summary>
    public Guid? AuthorizedBy { get; private set; }

    /// <summary>Gets the engine version.</summary>
    public int EngineVersion { get; private set; }

    /// <summary>Gets the print status.</summary>
    public string PrintStatus { get; private set; } = "NONE";

    /// <summary>Gets the reprint count.</summary>
    public int ReprintCount { get; private set; }

    /// <summary>When the pre-bill was printed; removing lines afterwards needs <c>sales.line.remove_after_print</c> (POS-01 RN-4).</summary>
    public DateTimeOffset? PreBillPrintedAt { get; private set; }

    /// <summary>Last edit of a draft (the purge job of POS-01 RN-7 looks at it).</summary>
    public DateTimeOffset LastActivityAt { get; private set; }

    /// <summary>Gets the doc discount type.</summary>
    public DiscountKind? DocDiscountType { get; private set; }

    /// <summary>Gets the doc discount value.</summary>
    public decimal? DocDiscountValue { get; private set; }

    /// <summary>Gets the doc discount reason.</summary>
    public string? DocDiscountReason { get; private set; }

    /// <summary>Gets the doc discount authorized by.</summary>
    public Guid? DocDiscountAuthorizedBy { get; private set; }

    /// <summary>The part of the document discount that the engine distributed (sum of the line shares).</summary>
    public decimal DocDiscountAmount { get; private set; }

    /// <summary>Gets the lines.</summary>
    public IReadOnlyList<SaleLine> Lines => _lines;

    /// <summary>The payments of the sale, in the order the client sent them (empty until it completes).</summary>
    public IReadOnlyList<Payment> Payments => _payments;

    /// <summary>Gets a value indicating whether it is editable.</summary>
    public bool IsEditable => SaleStatusRules.IsEditable(Status);

    /// <summary>Gets a value indicating whether has document discount.</summary>
    public bool HasDocumentDiscount => DocDiscountType is not null;

    /// <summary>Gets the tax breakdown.</summary>
    public IReadOnlyList<TaxBreakdownEntry> TaxBreakdown => Pricing.TaxBreakdown.Build(_lines.SelectMany(line => line.Taxes.Select(tax => tax.ToResult())));

    /// <summary>The amount the customer owes including the cash rounding adjustment stored with the sale.</summary>
    public decimal Payable => Total + RoundingAdjustment;

    // ----- creation ---------------------------------------------------------------------------------------------------------------

    /// <summary>Create.</summary>
    /// <param name="data">The data.</param>
    /// <param name="now">The now.</param>
    /// <returns>The result.</returns>
    public static Result<Sale> Create(NewSale data, DateTimeOffset now)
    {
        if (data.Id == Guid.Empty)
        {
            return SaleErrors.EmptyId();
        }

        var sale = new Sale
        {
            Id = data.Id ?? Guid.CreateVersion7(),
            BranchId = data.BranchId,
            RegisterId = data.RegisterId,
            TerminalId = data.TerminalId,
            CashSessionId = data.CashSessionId,
            CashierId = data.CashierId,
            CustomerId = data.CustomerId,
            Status = SaleStatus.Draft,
            Currency = data.Currency,
            MinorUnits = data.MinorUnits,
            RoundingModeSnapshot = data.RoundingMode,
            PricesIncludeTaxSnapshot = data.PricesIncludeTax,
            OfflineOrigin = data.OfflineOrigin,
            ClientCreatedAt = data.ClientCreatedAt,
            IssuedAt = now,
            LastActivityAt = now,
            EngineVersion = PricingEngine.EngineVersion,
        };
        return sale;
    }

    // ----- lines ------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Adds a variant: the same variant with the same price, no line discount and no note adds to the quantity of the existing line (POS-01
    /// RN-2); otherwise a new line, up to 500 per sale.
    /// </summary>
    public Result<SaleLine> AddLine(LineSpec spec, decimal quantity, DateTimeOffset now)
    {
        var editable = EnsureEditable();
        if (editable.IsFailure)
        {
            return editable.Error;
        }

        if (spec.UnitPrice < 0)
        {
            return SaleErrors.InvalidUnitPrice();
        }

        var existing = _lines.FirstOrDefault(line => line.CanMergeWith(spec));
        SaleLine line;
        if (existing is not null)
        {
            var merged = QuantityRules.Validate(existing.Quantity + quantity, existing.SellBy);
            if (merged.IsFailure)
            {
                return merged.Error;
            }

            existing.SetQuantity(existing.Quantity + quantity);
            line = existing;
        }
        else
        {
            var valid = QuantityRules.Validate(quantity, spec.SellBy);
            if (valid.IsFailure)
            {
                return valid.Error;
            }

            if (_lines.Count >= QuantityRules.MaxLines)
            {
                return SaleErrors.LineLimitExceeded();
            }

            line = SaleLine.Create(Id, (_lines.Count == 0 ? 0 : _lines.Max(line => line.LineNo)) + 1, spec, quantity);
            _lines.Add(line);
        }

        Changed(now);
        return line;
    }

    /// <summary>Sets the quantity of a line; zero removes it (POS-01 RN-4).</summary>
    public Result ChangeQuantity(Guid lineId, decimal quantity, DateTimeOffset now)
    {
        var found = FindEditableLine(lineId);
        if (found.IsFailure)
        {
            return found.Error;
        }

        if (quantity == 0)
        {
            _lines.Remove(found.Value);
            Changed(now);
            return Result.Success();
        }

        var valid = QuantityRules.Validate(quantity, found.Value.SellBy);
        if (valid.IsFailure)
        {
            return valid;
        }

        found.Value.SetQuantity(quantity);
        Changed(now);
        return Result.Success();
    }

    /// <summary>Remove line.</summary>
    /// <param name="lineId">The line identifier.</param>
    /// <param name="now">The now.</param>
    /// <returns>The result.</returns>
    public Result RemoveLine(Guid lineId, DateTimeOffset now)
    {
        var found = FindEditableLine(lineId);
        if (found.IsFailure)
        {
            return found.Error;
        }

        _lines.Remove(found.Value);
        Changed(now);
        return Result.Success();
    }

    /// <summary>Changes the unit price of a line (POS-01 RN-5). Authorization (<c>sales.price.override</c>) and the zero-price rule are checked by the caller.</summary>
    public Result OverrideUnitPrice(Guid lineId, decimal unitPrice, DateTimeOffset now)
    {
        var found = FindEditableLine(lineId);
        if (found.IsFailure)
        {
            return found.Error;
        }

        if (unitPrice < 0 || decimal.Round(unitPrice, 4) != unitPrice)
        {
            return SaleErrors.InvalidUnitPrice();
        }

        found.Value.SetUnitPrice(unitPrice);
        Changed(now);
        return Result.Success();
    }

    /// <summary>Set line note.</summary>
    /// <param name="lineId">The line identifier.</param>
    /// <param name="note">The note.</param>
    /// <param name="now">The now.</param>
    /// <returns>The result.</returns>
    public Result SetLineNote(Guid lineId, string? note, DateTimeOffset now)
    {
        var found = FindEditableLine(lineId);
        if (found.IsFailure)
        {
            return found.Error;
        }

        var trimmed = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (trimmed is { Length: > 200 })
        {
            return SaleErrors.NoteTooLong(200);
        }

        found.Value.SetNote(trimmed);
        Changed(now);
        return Result.Success();
    }

    // ----- discounts (POS-03) -----------------------------------------------------------------------------------------------------

    /// <summary>Sets (replaces) the discount of a line. PERCENT 0-100 with 2 decimals, AMOUNT up to the value of the line.</summary>
    public Result SetLineDiscount(Guid lineId, DiscountInput discount, string? reasonCode, DateTimeOffset now)
    {
        var found = FindEditableLine(lineId);
        if (found.IsFailure)
        {
            return found.Error;
        }

        var line = found.Value;
        if (line.NoDiscount)
        {
            return SaleErrors.ProductNotDiscountable(line.Sku);
        }

        var valid = ValidateDiscount(discount, line.GrossAmount);
        if (valid.IsFailure)
        {
            return valid;
        }

        line.SetDiscount(discount, reasonCode, null);
        Changed(now);
        return Result.Success();
    }

    /// <summary>Clear line discount.</summary>
    /// <param name="lineId">The line identifier.</param>
    /// <param name="now">The now.</param>
    /// <returns>The result.</returns>
    public Result ClearLineDiscount(Guid lineId, DateTimeOffset now)
    {
        var found = FindEditableLine(lineId);
        if (found.IsFailure)
        {
            return found.Error;
        }

        found.Value.ClearDiscount();
        Changed(now);
        return Result.Success();
    }

    /// <summary>Records the supervisor who authorized the discount of a line above the role limit.</summary>
    public Result AuthorizeLineDiscount(Guid lineId, Guid authorizedBy)
    {
        var found = FindEditableLine(lineId);
        if (found.IsFailure)
        {
            return found.Error;
        }

        found.Value.AuthorizeDiscount(authorizedBy);
        return Result.Success();
    }

    /// <summary>Sets (replaces) the document discount, prorated over the discountable lines by the engine.</summary>
    public Result SetDocumentDiscount(DiscountInput discount, string? reasonCode, DateTimeOffset now)
    {
        var editable = EnsureEditable();
        if (editable.IsFailure)
        {
            return editable.Error;
        }

        if (_lines.Count > 0 && _lines.All(line => line.NoDiscount))
        {
            return SaleErrors.NothingDiscountable();
        }

        var valid = ValidateDiscount(discount, _lines.Where(line => !line.NoDiscount).Sum(line => line.GrossAmount - line.DiscountAmount));
        if (valid.IsFailure)
        {
            return valid;
        }

        DocDiscountType = discount.Kind;
        DocDiscountValue = discount.Value;
        DocDiscountReason = reasonCode;
        DocDiscountAuthorizedBy = null;
        Changed(now);
        return Result.Success();
    }

    /// <summary>Clear document discount.</summary>
    /// <param name="now">The now.</param>
    /// <returns>The result.</returns>
    public Result ClearDocumentDiscount(DateTimeOffset now)
    {
        var editable = EnsureEditable();
        if (editable.IsFailure)
        {
            return editable.Error;
        }

        DocDiscountType = null;
        DocDiscountValue = null;
        DocDiscountReason = null;
        DocDiscountAuthorizedBy = null;
        Changed(now);
        return Result.Success();
    }

    /// <summary>Authorize document discount.</summary>
    /// <param name="authorizedBy">The authorized by.</param>
    /// <returns>The result.</returns>
    public Result AuthorizeDocumentDiscount(Guid authorizedBy)
    {
        var editable = EnsureEditable();
        if (editable.IsFailure)
        {
            return editable.Error;
        }

        DocDiscountAuthorizedBy = authorizedBy;
        return Result.Success();
    }

    // ----- header -----------------------------------------------------------------------------------------------------------------

    /// <summary>Set customer.</summary>
    /// <param name="customerId">The customer identifier.</param>
    /// <param name="now">The now.</param>
    /// <returns>The result.</returns>
    public Result SetCustomer(Guid customerId, DateTimeOffset now)
    {
        var editable = EnsureEditable();
        if (editable.IsFailure)
        {
            return editable.Error;
        }

        CustomerId = customerId;
        LastActivityAt = now;
        return Result.Success();
    }

    /// <summary>Set note.</summary>
    /// <param name="note">The note.</param>
    /// <param name="now">The now.</param>
    /// <returns>The result.</returns>
    public Result SetNote(string? note, DateTimeOffset now)
    {
        var editable = EnsureEditable();
        if (editable.IsFailure)
        {
            return editable.Error;
        }

        var trimmed = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (trimmed is { Length: > 500 })
        {
            return SaleErrors.NoteTooLong(500);
        }

        Note = trimmed;
        LastActivityAt = now;
        return Result.Success();
    }

    /// <summary>DRAFT to DISCARDED. The lines stay for the record.</summary>
    public Result Discard(DateTimeOffset now)
    {
        var editable = EnsureEditable();
        if (editable.IsFailure)
        {
            return editable.Error;
        }

        Status = SaleStatus.Discarded;
        LastActivityAt = now;
        return Result.Success();
    }

    // ----- hooks of the payment phase (F5b) -----------------------------------------------------------------------------------------

    /// <summary>
    /// Re-resolves the tax of every line (the profile by variant id) at <paramref name="issuedAt"/> and reprices (CFG-05 RN-4: a sale uses the rate
    /// valid at its <c>issued_at</c>). Variants without an entry keep their snapshot.
    /// </summary>
    public Result Reprice(IReadOnlyDictionary<Guid, TaxProfileSnapshot> taxProfilesByVariant, DateTimeOffset issuedAt, DateTimeOffset now)
    {
        var editable = EnsureEditable();
        if (editable.IsFailure)
        {
            return editable.Error;
        }

        foreach (var line in _lines)
        {
            if (taxProfilesByVariant.TryGetValue(line.VariantId, out var profile))
            {
                line.SetTaxProfile(profile);
            }
        }

        IssuedAt = issuedAt;
        Changed(now);
        return Result.Success();
    }

    /// <summary>The cost of each unit sold (average cost of the stock ledger), by line id.</summary>
    public void RecordCostSnapshots(IReadOnlyDictionary<Guid, decimal> unitCostByLine)
    {
        foreach (var line in _lines)
        {
            if (unitCostByLine.TryGetValue(line.Id, out var cost))
            {
                line.SetCostSnapshot(cost);
            }
        }
    }

    /// <summary>
    /// DRAFT to COMPLETED with the ticket number and the figures of the payment (PAG-01/PAG-02). The payments, when given, become part of the sale;
    /// <paramref name="paidTotal"/> is their net sum (the payable amount) and <paramref name="changeTotal"/> the change returned.
    /// </summary>
    public Result Complete(string ticketNumber, decimal roundingAdjustment, decimal paidTotal, decimal changeTotal, DateTimeOffset now, IReadOnlyList<Payment>? payments = null)
    {
        var editable = EnsureEditable();
        if (editable.IsFailure)
        {
            return editable.Error;
        }

        if (_lines.Count == 0)
        {
            return SaleErrors.Empty();
        }

        if (string.IsNullOrWhiteSpace(ticketNumber))
        {
            return SaleErrors.TicketNumberRequired();
        }

        Status = SaleStatus.Completed;
        TicketNumber = ticketNumber;
        RoundingAdjustment = roundingAdjustment;
        PaidTotal = paidTotal;
        ChangeTotal = changeTotal;
        CompletedAt = now;
        LastActivityAt = now;
        if (payments is not null)
        {
            _payments.AddRange(payments);
        }

        return Result.Success();
    }

    /// <summary>
    /// COMPLETED to VOIDED (POS-06). The sale keeps its ticket number and its captured payments become REFUNDED (cash comes out of the drawer, the
    /// rest is returned by hand).
    /// </summary>
    public Result Void(string reasonCode, string? note, Guid voidedBy, Guid? authorizedBy, DateTimeOffset now)
    {
        if (!SaleStatusRules.CanTransition(Status, SaleStatus.Voided))
        {
            return SaleErrors.NotVoidable(Status);
        }

        if (string.IsNullOrWhiteSpace(reasonCode))
        {
            return SaleErrors.VoidReasonRequired();
        }

        foreach (var payment in _payments.Where(payment => payment.Status == PaymentStatus.Captured))
        {
            var refunded = payment.Refund();
            if (refunded.IsFailure)
            {
                return refunded;
            }
        }

        Status = SaleStatus.Voided;
        VoidReason = reasonCode.Trim().ToUpperInvariant();
        VoidNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        VoidedBy = voidedBy;
        AuthorizedBy = authorizedBy;
        VoidedAt = now;
        LastActivityAt = now;
        return Result.Success();
    }

    /// <summary>
    /// Counts a reprint of a COMPLETED or VOIDED sale (TIC-03 RN-4) and returns its number. The state of the sale does not change.
    /// </summary>
    public Result<int> RegisterReprint(DateTimeOffset now)
    {
        if (Status is not (SaleStatus.Completed or SaleStatus.Voided))
        {
            return SaleErrors.NoReceipt(Status);
        }

        ReprintCount++;
        LastActivityAt = now;
        return ReprintCount;
    }

    /// <summary>Records what the client reported about the print of the receipt (TIC-01 RN-5); never changes the status of the sale.</summary>
    public Result SetPrintStatus(string status, DateTimeOffset now)
    {
        if (!PrintStatuses.IsReportable(status))
        {
            return SaleErrors.InvalidPrintStatus();
        }

        if (Status is not (SaleStatus.Completed or SaleStatus.Voided))
        {
            return SaleErrors.NoReceipt(Status);
        }

        PrintStatus = status;
        LastActivityAt = now;
        return Result.Success();
    }

    // ----- internals --------------------------------------------------------------------------------------------------------------

    private Result EnsureEditable() =>
        IsEditable
            ? Result.Success()
            : SaleErrors.NotEditable(Status);

    private Result<SaleLine> FindEditableLine(Guid lineId)
    {
        var editable = EnsureEditable();
        if (editable.IsFailure)
        {
            return editable.Error;
        }

        return _lines.FirstOrDefault(line => line.Id == lineId) is { } line
            ? line
            : SaleErrors.LineNotFound();
    }

    private static Result ValidateDiscount(DiscountInput discount, decimal available)
    {
        if (discount.Kind == DiscountKind.Percent)
        {
            return discount.Value is > 0 and <= 100 && decimal.Round(discount.Value, 2) == discount.Value
                ? Result.Success()
                : SaleErrors.InvalidPercentage();
        }

        if (discount.Value <= 0)
        {
            return SaleErrors.InvalidDiscountAmount();
        }

        return discount.Value <= available
            ? Result.Success()
            : SaleErrors.DiscountExceedsAmount(discount.Value, available);
    }

    private void Changed(DateTimeOffset now)
    {
        LastActivityAt = now;
        Recalculate();
    }

    /// <summary>Runs the engine over the lines and copies its output into the aggregate (the only place where amounts are written).</summary>
    private void Recalculate()
    {
        var request = new PricingRequest(
            [.. _lines.OrderBy(line => line.LineNo).Select(line => line.ToPricingInput())],
            DocDiscountType is { } kind && DocDiscountValue is { } value ? new DiscountInput(kind, value) : null,
            PricesIncludeTaxSnapshot,
            MinorUnits,
            RoundingModeSnapshot);
        var result = PricingEngine.Calculate(request);

        var byKey = _lines.ToDictionary(line => line.Id.ToString("N"));
        foreach (var priced in result.Lines)
        {
            byKey[priced.LineKey].ApplyPricing(priced);
        }

        Subtotal = result.Subtotal;
        DiscountTotal = result.DiscountTotal;
        TaxTotal = result.TaxTotal;
        Total = result.Total;
        DocDiscountAmount = result.DocumentDiscountAmount;
        EngineVersion = result.EngineVersion;
        if (_lines.Count == 0)
        {
            // An empty cart keeps no document discount.
            DocDiscountType = null;
            DocDiscountValue = null;
            DocDiscountReason = null;
            DocDiscountAuthorizedBy = null;
        }
    }
}
