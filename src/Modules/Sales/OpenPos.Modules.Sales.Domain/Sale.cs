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

    /// <summary>A register holds at most this many PARKED sales (POS-02 RN-3).</summary>
    public const int MaxParkedPerRegister = 20;

    /// <summary>Longest label of a parked sale (POS-02 RN-1).</summary>
    public const int MaxParkLabelLength = 40;

    /// <summary>A sale is split into at least this many parts (POS-05 RN-1).</summary>
    public const int MinSplitParts = 2;

    /// <summary>A sale is split into at most this many parts (POS-05 RN-1).</summary>
    public const int MaxSplitParts = 10;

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

    /// <summary>
    /// Gets a value indicating whether the sale was applied by the sync push of a terminal (<see cref="CreateOffline"/>), whose <see cref="CashierId"/> is only the operator the
    /// terminal claimed. <see cref="OfflineOrigin"/> cannot tell: the online API accepts it too (ADR 0017 §15).
    /// </summary>
    public bool SyncApplied { get; private set; }

    /// <summary>Gets the client created at.</summary>
    public DateTimeOffset? ClientCreatedAt { get; private set; }

    /// <summary>Gets the version of the catalog snapshot the terminal sold from (<c>catalog_version</c>); set only on offline sales, for audit (OFF-01 RN-5).</summary>
    public string? CatalogSnapshotVersion { get; private set; }

    /// <summary>Gets the provisional ticket number the terminal printed when it sold offline without a ticket block (<c>OFF-&lt;terminal&gt;-&lt;seq&gt;</c>); <see cref="TicketNumber"/> is then the number the register gave it (OFF-02 RN-8).</summary>
    public string? ProvisionalTicketNumber { get; private set; }

    /// <summary>Gets a value indicating whether the sale reached the server after its cash session was closed (OFF-02 RN-9).</summary>
    public bool LateSync { get; private set; }

    /// <summary>Gets the clock skew of the terminal, in milliseconds, that <see cref="IssuedAt"/> was corrected by; null when it was not corrected (OFF-02 RN-7).</summary>
    public long? ClockSkewMs { get; private set; }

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

    /// <summary>When the layaway expires (PAG-03 RN-5); it is never cancelled by itself.</summary>
    public DateTimeOffset? LayawayExpiresAt { get; private set; }

    /// <summary>When the layaway was cancelled.</summary>
    public DateTimeOffset? CancelledAt { get; private set; }

    /// <summary>Why the layaway was cancelled.</summary>
    public string? CancelReason { get; private set; }

    /// <summary>Who cancelled the layaway.</summary>
    public Guid? CancelledBy { get; private set; }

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

    /// <summary>Where the document discount comes from (CLI-03 RN-7); <see cref="DocDiscountSource.Manual"/> while there is none.</summary>
    public DocDiscountSource DocDiscountSource { get; private set; } = DocDiscountSource.Manual;

    /// <summary>The loyalty points the LOYALTY document discount redeems, or null.</summary>
    public int? DocDiscountPoints { get; private set; }

    /// <summary>The coupon of the COUPON document discount, or null.</summary>
    public Guid? DocDiscountCouponId { get; private set; }

    /// <summary>The code of the coupon of the COUPON document discount (a snapshot for the receipt and the API), or null.</summary>
    public string? DocDiscountCouponCode { get; private set; }

    /// <summary>The part of the document discount that the engine distributed (sum of the line shares).</summary>
    public decimal DocDiscountAmount { get; private set; }

    /// <summary>When the sale was last parked (POS-02); kept after it is resumed.</summary>
    public DateTimeOffset? ParkedAt { get; private set; }

    /// <summary>Who parked the sale; kept when another cashier resumes it.</summary>
    public Guid? ParkedBy { get; private set; }

    /// <summary>Free label of the parked sale ("Mesa 4").</summary>
    public string? ParkedLabel { get; private set; }

    /// <summary>The sale this one was split from (POS-05), null for ordinary sales.</summary>
    public Guid? SplitFromId { get; private set; }

    /// <summary>The child sales of a SPLIT sale (POS-05), empty otherwise.</summary>
    public IReadOnlyList<Guid> SplitInto { get; private set; } = [];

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

    /// <summary>
    /// Creates a COMPLETED sale from the document a terminal charged offline (OFF-02 RN-6): lines, taxes, totals and payments are stored as the client
    /// computed them; nothing is recalculated.
    /// </summary>
    /// <param name="data">The document.</param>
    /// <returns>The completed sale, or the error.</returns>
    public static Result<Sale> CreateOffline(OfflineSaleData data)
    {
        if (data.Header.Id is null || data.Header.Id == Guid.Empty)
        {
            return SaleErrors.EmptyId();
        }

        if (data.Lines.Count == 0)
        {
            return SaleErrors.Empty();
        }

        var header = data.Header;
        var sale = new Sale
        {
            Id = header.Id.Value,
            BranchId = header.BranchId,
            RegisterId = header.RegisterId,
            TerminalId = header.TerminalId,
            CashSessionId = header.CashSessionId,
            CashierId = header.CashierId,
            CustomerId = header.CustomerId,
            Status = SaleStatus.Completed,
            Currency = header.Currency,
            MinorUnits = header.MinorUnits,
            RoundingModeSnapshot = header.RoundingMode,
            PricesIncludeTaxSnapshot = header.PricesIncludeTax,
            OfflineOrigin = true,
            SyncApplied = true,
            ClientCreatedAt = header.ClientCreatedAt,
            CatalogSnapshotVersion = data.CatalogSnapshotVersion,
            IssuedAt = data.IssuedAt,
            CompletedAt = data.CompletedAt,
            LastActivityAt = data.CompletedAt,
            EngineVersion = PricingEngine.EngineVersion,
            TicketNumber = data.TicketNumber,
            ProvisionalTicketNumber = data.ProvisionalTicketNumber,
            LateSync = data.LateSync,
            ClockSkewMs = data.ClockSkewMs,
            Subtotal = data.Subtotal,
            DiscountTotal = data.DiscountTotal,
            TaxTotal = data.TaxTotal,
            Total = data.Total,
            RoundingAdjustment = data.RoundingAdjustment,
            Note = string.IsNullOrWhiteSpace(data.Note) ? null : data.Note.Trim(),
        };

        foreach (var item in data.Lines)
        {
            var lineNo = sale._lines.Count + 1;
            var line = SaleLine.CreateOffline(sale.Id, lineNo, item);
            sale._lines.Add(line);
            foreach (var modifier in item.Modifiers)
            {
                sale._lines.Add(SaleLine.CreateOfflineModifier(sale.Id, sale._lines.Count + 1, line, modifier, item.Quantity));
            }
        }

        if (data.DocumentDiscount is { } discount)
        {
            sale.PutDocumentDiscount(discount.Input, discount.Source, discount.ReasonCode, null, discount.CouponId, discount.CouponCode);
            sale.DocDiscountAmount = sale._lines.Sum(line => line.DocumentDiscountShare);
        }

        var position = 0;
        foreach (var planned in data.Payments)
        {
            sale._payments.Add(Payment.Create(sale.Id, sale.CashSessionId, planned, position++));
        }

        sale.PaidTotal = data.Payments.Sum(payment => payment.Amount);
        sale.ChangeTotal = data.Payments.Sum(payment => payment.ChangeAmount);
        return sale;
    }

    // ----- lines ------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Adds a variant: the same variant with the same price, no line discount and no note adds to the quantity of the existing line (POS-01
    /// RN-2); otherwise a new line, up to 500 per sale.
    /// </summary>
    public Result<SaleLine> AddLine(LineSpec spec, decimal quantity, DateTimeOffset now) => AddLine(spec, quantity, null, now);

    /// <summary>
    /// Adds a variant with the modifiers the cashier picked (CAT-05): every modifier becomes a sub-line that follows the quantity of the line. The line
    /// merges into an existing one only when it carries exactly the same modifiers; sub-lines do not count for the line limit.
    /// </summary>
    /// <param name="spec">The variant and its snapshots.</param>
    /// <param name="quantity">The quantity.</param>
    /// <param name="modifiers">The modifiers already validated against the catalog, or null for none.</param>
    /// <param name="now">The instant.</param>
    /// <returns>The line (the parent of the sub-lines), or the error.</returns>
    public Result<SaleLine> AddLine(LineSpec spec, decimal quantity, IReadOnlyList<ModifierSpec>? modifiers, DateTimeOffset now)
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

        var wanted = (modifiers ?? []).Select(modifier => modifier.OptionId).Order().ToList();
        var existing = _lines.FirstOrDefault(line => line.CanMergeWith(spec) && ModifierIdsOf(line).SequenceEqual(wanted));
        SaleLine line;
        if (existing is not null)
        {
            var merged = QuantityRules.Validate(existing.Quantity + quantity, existing.SellBy);
            if (merged.IsFailure)
            {
                return merged.Error;
            }

            SetLineQuantity(existing, existing.Quantity + quantity);
            line = existing;
        }
        else
        {
            var valid = QuantityRules.Validate(quantity, spec.SellBy);
            if (valid.IsFailure)
            {
                return valid.Error;
            }

            if (_lines.Count(candidate => !candidate.IsModifier) >= QuantityRules.MaxLines)
            {
                return SaleErrors.LineLimitExceeded();
            }

            var next = (_lines.Count == 0 ? 0 : _lines.Max(candidate => candidate.LineNo)) + 1;
            line = SaleLine.Create(Id, next, spec, quantity);
            _lines.Add(line);
            foreach (var modifier in modifiers ?? [])
            {
                next++;
                _lines.Add(SaleLine.CreateModifier(Id, next, line, modifier, quantity));
            }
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
            RemoveWithModifiers(found.Value);
            Changed(now);
            return Result.Success();
        }

        var valid = QuantityRules.Validate(quantity, found.Value.SellBy);
        if (valid.IsFailure)
        {
            return valid;
        }

        SetLineQuantity(found.Value, quantity);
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

        RemoveWithModifiers(found.Value);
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

        var taken = EnsureDocumentDiscountFree(DocDiscountSource.Manual);
        if (taken.IsFailure)
        {
            return taken;
        }

        var valid = ValidateDiscount(discount, DiscountableBase);
        if (valid.IsFailure)
        {
            return valid;
        }

        PutDocumentDiscount(discount, DocDiscountSource.Manual, reasonCode, null, null, null);
        Changed(now);
        return Result.Success();
    }

    /// <summary>
    /// Sets (replaces) the LOYALTY document discount (CLI-03 RN-3): an AMOUNT worth the points redeemed, no reason and no role limit. DOCUMENT_DISCOUNT_TAKEN
    /// when a manual or coupon discount is there; DISCOUNT_EXCEEDS_AMOUNT when it is worth more than what can be discounted.
    /// </summary>
    /// <param name="points">The points to redeem.</param>
    /// <param name="amount">What they are worth.</param>
    /// <param name="now">The current instant.</param>
    /// <returns>Success, or the error.</returns>
    public Result SetLoyaltyDiscount(int points, decimal amount, DateTimeOffset now)
    {
        var editable = EnsureEditable();
        if (editable.IsFailure)
        {
            return editable.Error;
        }

        var taken = EnsureDocumentDiscountFree(DocDiscountSource.Loyalty);
        if (taken.IsFailure)
        {
            return taken;
        }

        if (_lines.Count == 0 || _lines.All(line => line.NoDiscount))
        {
            return SaleErrors.NothingDiscountable();
        }

        var discount = new DiscountInput(DiscountKind.Amount, amount);
        var valid = ValidateDiscount(discount, DiscountableBase);
        if (valid.IsFailure)
        {
            return valid;
        }

        PutDocumentDiscount(discount, DocDiscountSource.Loyalty, null, points, null, null);
        Changed(now);
        return Result.Success();
    }

    /// <summary>
    /// Sets (replaces) the COUPON document discount (CLI-03 RN-6): a PERCENT or an AMOUNT as the coupon says (the pricing engine caps the applied amount to what can be discounted); no reason and no role
    /// limit. DOCUMENT_DISCOUNT_TAKEN when a manual or loyalty discount is there.
    /// </summary>
    /// <param name="coupon">The coupon, already validated against the sale.</param>
    /// <param name="now">The current instant.</param>
    /// <returns>Success, or the error.</returns>
    public Result SetCouponDiscount(Coupon coupon, DateTimeOffset now)
    {
        var editable = EnsureEditable();
        if (editable.IsFailure)
        {
            return editable.Error;
        }

        var taken = EnsureDocumentDiscountFree(DocDiscountSource.Coupon);
        if (taken.IsFailure)
        {
            return taken;
        }

        if (_lines.Count == 0 || _lines.All(line => line.NoDiscount) || DiscountableBase <= 0m)
        {
            return SaleErrors.NothingDiscountable();
        }

        PutDocumentDiscount(CouponRules.DiscountFor(coupon), DocDiscountSource.Coupon, null, null, coupon.Id, coupon.Code);
        Changed(now);
        return Result.Success();
    }

    /// <summary>The amount the lines that accept a discount are worth after their own discounts: the base of the document discount.</summary>
    public decimal DiscountableBase => _lines.Where(line => !line.NoDiscount).Sum(line => line.GrossAmount - line.DiscountAmount);

    /// <summary>The purchase amount a coupon minimum is compared with: every line after its own discount, before the document discount.</summary>
    public decimal PurchaseAmount => _lines.Sum(line => line.GrossAmount - line.DiscountAmount);

    /// <summary>
    /// The loyalty points the sale redeems when it completes: the points of the discount, reduced in proportion when the engine ended up discounting
    /// less than it was asked (a line removed after the points were applied), rounded up so a point is never given for free.
    /// </summary>
    /// <returns>The points, zero when there is no LOYALTY discount or nothing was discounted.</returns>
    public int EffectiveLoyaltyPoints()
    {
        if (DocDiscountSource != DocDiscountSource.Loyalty || DocDiscountPoints is not { } points || DocDiscountValue is not { } asked || asked <= 0m)
        {
            return 0;
        }

        return DocDiscountAmount >= asked ? points : (int)decimal.Ceiling(points * DocDiscountAmount / asked);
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

        ResetDocumentDiscount();
        Changed(now);
        return Result.Success();
    }

    /// <summary>Removes the document discount of one source (CLI-03): NOT_FOUND when the discount there is of another source or there is none.</summary>
    /// <param name="source">The source to remove.</param>
    /// <param name="now">The current instant.</param>
    /// <returns>Success, or the error.</returns>
    public Result ClearDocumentDiscountOf(DocDiscountSource source, DateTimeOffset now)
    {
        var editable = EnsureEditable();
        if (editable.IsFailure)
        {
            return editable.Error;
        }

        if (!HasDocumentDiscount || DocDiscountSource != source)
        {
            return SaleErrors.NoDocumentDiscountOf(source);
        }

        ResetDocumentDiscount();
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

        var dropsLoyalty = customerId != CustomerId && DocDiscountSource == DocDiscountSource.Loyalty && HasDocumentDiscount;
        CustomerId = customerId;
        if (dropsLoyalty)
        {
            // The points belong to the previous customer: the discount goes away with them (CLI-03 RN-3).
            ResetDocumentDiscount();
            Changed(now);
        }
        else
        {
            LastActivityAt = now;
        }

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

    /// <summary>
    /// A sale without activity for longer than <see cref="DraftExpiry"/> becomes DISCARDED: a DRAFT (POS-01 RN-7) or a PARKED one (POS-02 RN-5).
    /// The lines stay for the record.
    /// </summary>
    public Result DiscardStale(DateTimeOffset now)
    {
        if (!SaleStatusRules.IsPurgeable(Status))
        {
            return SaleErrors.NotEditable(Status);
        }

        Status = SaleStatus.Discarded;
        LastActivityAt = now;
        return Result.Success();
    }

    // ----- parking (POS-02) -------------------------------------------------------------------------------------------------------

    /// <summary>
    /// DRAFT to PARKED (POS-02 RN-1/RN-3). Needs at least one line (EMPTY_SALE) and a label of at most 40 characters; the register may hold at
    /// most 20 parked sales (PARKED_LIMIT_EXCEEDED). The caller counts them under the lock of the register so the limit holds under concurrency.
    /// </summary>
    /// <param name="label">The optional label.</param>
    /// <param name="parkedBy">Who parks the sale.</param>
    /// <param name="parkedInRegister">How many sales of the register are PARKED right now.</param>
    /// <param name="now">The instant.</param>
    /// <returns>The result.</returns>
    public Result Park(string? label, Guid parkedBy, int parkedInRegister, DateTimeOffset now)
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

        var trimmed = string.IsNullOrWhiteSpace(label) ? null : label.Trim();
        if (trimmed is { Length: > MaxParkLabelLength })
        {
            return SaleErrors.LabelTooLong(MaxParkLabelLength);
        }

        if (parkedInRegister >= MaxParkedPerRegister)
        {
            return SaleErrors.ParkedLimitExceeded(MaxParkedPerRegister);
        }

        Status = SaleStatus.Parked;
        ParkedAt = now;
        ParkedBy = parkedBy;
        ParkedLabel = trimmed;
        LastActivityAt = now;
        return Result.Success();
    }

    /// <summary>Whether the sale can be resumed from a terminal of <paramref name="registerId"/>: it is PARKED and the register is its own (POS-02 RN-2).</summary>
    /// <param name="registerId">The register of the terminal that resumes.</param>
    /// <returns>Success, SALE_NOT_EDITABLE or SALE_REGISTER_MISMATCH.</returns>
    public Result EnsureResumableFrom(Guid registerId)
    {
        if (Status != SaleStatus.Parked)
        {
            return SaleErrors.NotParked(Status);
        }

        return registerId == RegisterId
            ? Result.Success()
            : SaleErrors.RegisterMismatch();
    }

    /// <summary>PARKED to DRAFT; the resuming cashier becomes the cashier of the sale and <see cref="ParkedBy"/> is kept (POS-02 RN-2).</summary>
    /// <param name="registerId">The register of the terminal that resumes.</param>
    /// <param name="cashierId">The resuming cashier.</param>
    /// <param name="now">The instant.</param>
    /// <returns>The result.</returns>
    public Result Resume(Guid registerId, Guid cashierId, DateTimeOffset now)
    {
        var resumable = EnsureResumableFrom(registerId);
        if (resumable.IsFailure)
        {
            return resumable;
        }

        Status = SaleStatus.Draft;
        CashierId = cashierId;
        LastActivityAt = now;
        return Result.Success();
    }

    // ----- split (POS-05) ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// DRAFT to SPLIT (POS-05): every quantity of every line is assigned exactly to 2-10 parts and each part becomes a DRAFT child sale with the same
    /// register, terminal, cash session, customer and note. Portions keep price, override, note, discount reason and authorizer; a PERCENT line
    /// discount is copied, an AMOUNT one is prorated by quantity; a PERCENT document discount is copied, an AMOUNT one is prorated by the net of each
    /// child (the rounding residue goes to the largest). The engine prices every child.
    /// </summary>
    /// <param name="parts">The parts.</param>
    /// <param name="cashierId">The cashier that splits, owner of the children.</param>
    /// <param name="now">The instant.</param>
    /// <returns>The children in the order of the parts, or VALIDATION_FAILED, INVALID_QUANTITY, SPLIT_INCOMPLETE or SALE_NOT_EDITABLE.</returns>
    public Result<IReadOnlyList<Sale>> Split(IReadOnlyList<SplitPart> parts, Guid cashierId, DateTimeOffset now)
    {
        var editable = EnsureEditable();
        if (editable.IsFailure)
        {
            return editable.Error;
        }

        var checkedParts = ValidateSplit(parts);
        if (checkedParts.IsFailure)
        {
            return checkedParts.Error;
        }

        var children = new List<Sale>([.. parts.Select(_ => NewChild(cashierId, now))]);

        // The AMOUNT discount of a line is prorated by quantity over the parts that hold a portion of it.
        var lineShares = new Dictionary<(Guid LineId, int Part), decimal>();
        foreach (var line in _lines.Where(line => line.DiscountType == DiscountKind.Amount && line.DiscountValue is not null))
        {
            var holders = Enumerable.Range(0, parts.Count).Where(index => parts[index].Lines.Any(item => item.LineId == line.Id)).ToList();
            var shares = DiscountProration.Prorate(
                line.DiscountValue!.Value,
                [.. holders.Select(index => parts[index].Lines.Single(item => item.LineId == line.Id).Quantity)],
                MinorUnits,
                RoundingModeSnapshot);
            for (var i = 0; i < holders.Count; i++)
            {
                lineShares[(line.Id, holders[i])] = shares[i];
            }
        }

        for (var index = 0; index < parts.Count; index++)
        {
            var child = children[index];
            foreach (var item in parts[index].Lines.OrderBy(item => _lines.First(line => line.Id == item.LineId).LineNo))
            {
                var source = _lines.First(line => line.Id == item.LineId);
                DiscountInput? discount = source.DiscountType switch
                {
                    DiscountKind.Percent when source.DiscountValue is { } percent => new DiscountInput(DiscountKind.Percent, percent),
                    DiscountKind.Amount when lineShares.TryGetValue((source.Id, index), out var share) && share > 0 => new DiscountInput(DiscountKind.Amount, share),
                    _ => null,
                };
                var portion = source.CreatePortion(child.Id, child._lines.Count + 1, item.Quantity, discount);
                child._lines.Add(portion);
                foreach (var modifier in _lines.Where(candidate => candidate.ParentLineId == source.Id).OrderBy(candidate => candidate.LineNo))
                {
                    child._lines.Add(modifier.CreateModifierPortion(child.Id, child._lines.Count + 1, portion, item.Quantity));
                }
            }

            child.Recalculate();
        }

        CopyDocumentDiscount(children);

        foreach (var child in children)
        {
            child.LastActivityAt = now;
        }

        Status = SaleStatus.Split;
        SplitInto = [.. children.Select(child => child.Id)];
        LastActivityAt = now;
        return children;
    }

    private Result ValidateSplit(IReadOnlyList<SplitPart> parts)
    {
        if (parts.Count is < MinSplitParts or > MaxSplitParts)
        {
            return SaleErrors.InvalidSplit("parts", $"between {MinSplitParts} and {MaxSplitParts} parts are needed");
        }

        var assigned = _lines.Where(line => !line.IsModifier).ToDictionary(line => line.Id, _ => 0m);
        for (var index = 0; index < parts.Count; index++)
        {
            var items = parts[index].Lines;
            if (items.Count == 0)
            {
                return SaleErrors.InvalidSplit($"parts[{index}].lines", "each part needs at least one line");
            }

            if (items.Select(item => item.LineId).Distinct().Count() != items.Count)
            {
                return SaleErrors.InvalidSplit($"parts[{index}].lines", "a line appears more than once in the part");
            }

            foreach (var item in items)
            {
                var line = _lines.FirstOrDefault(candidate => candidate.Id == item.LineId);
                if (line is null)
                {
                    return SaleErrors.InvalidSplit($"parts[{index}].lines", $"line {item.LineId} does not belong to the sale");
                }

                if (line.IsModifier)
                {
                    return SaleErrors.LineIsModifier();
                }

                var valid = QuantityRules.Validate(item.Quantity, line.SellBy);
                if (valid.IsFailure)
                {
                    return valid;
                }

                assigned[line.Id] += item.Quantity;
            }
        }

        var shortfalls = _lines
            .Where(line => !line.IsModifier && assigned[line.Id] != line.Quantity)
            .OrderBy(line => line.LineNo)
            .Select(line => new SplitShortfall(line.Id, line.Quantity, assigned[line.Id]))
            .ToList();
        return shortfalls.Count == 0
            ? Result.Success()
            : SaleErrors.SplitIncomplete(shortfalls);
    }

    private Sale NewChild(Guid cashierId, DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BranchId = BranchId,
            RegisterId = RegisterId,
            TerminalId = TerminalId,
            CashSessionId = CashSessionId,
            CashierId = cashierId,
            CustomerId = CustomerId,
            Status = SaleStatus.Draft,
            Currency = Currency,
            MinorUnits = MinorUnits,
            RoundingModeSnapshot = RoundingModeSnapshot,
            PricesIncludeTaxSnapshot = PricesIncludeTaxSnapshot,
            Note = Note,
            SplitFromId = Id,
            IssuedAt = now,
            LastActivityAt = now,
            EngineVersion = PricingEngine.EngineVersion,
        };

    /// <summary>
    /// Copies the document discount to the children: PERCENT as it is, AMOUNT prorated by the amount each child has left after its line discounts
    /// (the base the engine distributes the discount over). Reason and authorization are copied, no permission is asked again.
    /// </summary>
    private void CopyDocumentDiscount(List<Sale> children)
    {
        // Only a manual discount follows the parts: the points and the coupon are redeemed by one sale and cannot be redeemed twice (CLI-03).
        if (DocDiscountType is not { } kind || DocDiscountValue is not { } value || DocDiscountSource != DocDiscountSource.Manual)
        {
            return;
        }

        var amounts = new decimal[children.Count];
        if (kind == DiscountKind.Amount)
        {
            var bases = children.Select(child => child._lines.Where(line => !line.NoDiscount).Sum(line => line.GrossAmount - line.DiscountAmount)).ToList();
            var shares = DiscountProration.Prorate(value, bases, MinorUnits, RoundingModeSnapshot);
            for (var i = 0; i < amounts.Length; i++)
            {
                amounts[i] = Math.Min(shares[i], bases[i]);
            }
        }

        for (var i = 0; i < children.Count; i++)
        {
            var carries = kind == DiscountKind.Percent || amounts[i] > 0;
            if (!carries)
            {
                continue;
            }

            var child = children[i];
            child.DocDiscountType = kind;
            child.DocDiscountValue = kind == DiscountKind.Percent ? value : amounts[i];
            child.DocDiscountReason = DocDiscountReason;
            child.DocDiscountAuthorizedBy = DocDiscountAuthorizedBy;
            child.Recalculate();
        }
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

    // ----- layaway (PAG-03) ---------------------------------------------------------------------------------------------------------

    /// <summary>What a layaway still has to receive: the total less what the installments paid (the cash rounding is only decided by the last one).</summary>
    public decimal LayawayBalance => LayawayRules.Balance(Payable, PaidTotal);

    /// <summary>
    /// DRAFT to PARTIALLY_PAID (PAG-03 RN-1): the deposit becomes the first payments, the prices, taxes and discounts stay frozen (a PARTIALLY_PAID sale is
    /// not editable) and the sale gets its expiry. No ticket number is taken: it comes with the final payment.
    /// </summary>
    /// <param name="plan">The planned deposit; it must not complete the sale.</param>
    /// <param name="cashSessionId">The cash session that received the deposit.</param>
    /// <param name="expiresAt">When the layaway expires.</param>
    /// <param name="now">The current instant.</param>
    /// <returns>Success, or the reason the sale cannot start a layaway.</returns>
    public Result StartLayaway(PaymentPlan plan, Guid cashSessionId, DateTimeOffset expiresAt, DateTimeOffset now)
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

        if (expiresAt <= now)
        {
            return SaleErrors.InvalidExpiry();
        }

        Status = SaleStatus.PartiallyPaid;
        LayawayExpiresAt = expiresAt;
        AddInstallment(plan, cashSessionId);
        LastActivityAt = now;
        return Result.Success();
    }

    /// <summary>
    /// Adds a partial installment to a PARTIALLY_PAID sale (PAG-03 RN-3); the sale stays PARTIALLY_PAID. The payments keep the cash session that received
    /// them and continue the positions of the earlier ones.
    /// </summary>
    /// <param name="plan">The planned installment; it must not complete the sale.</param>
    /// <param name="cashSessionId">The cash session that received the payments.</param>
    /// <param name="now">The current instant.</param>
    /// <returns>Success, or SALE_NOT_PARTIALLY_PAID.</returns>
    public Result AddLayawayPayments(PaymentPlan plan, Guid cashSessionId, DateTimeOffset now)
    {
        if (Status != SaleStatus.PartiallyPaid)
        {
            return SaleErrors.NotPartiallyPaid(Status);
        }

        AddInstallment(plan, cashSessionId);
        LastActivityAt = now;
        return Result.Success();
    }

    /// <summary>
    /// PARTIALLY_PAID to COMPLETED with the last installment (PAG-03 RN-3): the sale takes the ticket number of the register where it is completed and
    /// moves to that register and cash session (so it counts in the session and day it is completed, RN-8); the earlier payments stay in the session
    /// that received them.
    /// </summary>
    /// <param name="ticketNumber">The ticket number of the register that completes the sale.</param>
    /// <param name="plan">The final installment, planned over what was pending.</param>
    /// <param name="registerId">The register that completes the sale.</param>
    /// <param name="terminalId">The terminal that completes it.</param>
    /// <param name="cashSessionId">The cash session that receives the last payments.</param>
    /// <param name="cashierId">Who receives the last payment.</param>
    /// <param name="now">The current instant.</param>
    /// <returns>Success, or SALE_NOT_PARTIALLY_PAID.</returns>
    public Result CompleteLayaway(string ticketNumber, PaymentPlan plan, Guid registerId, Guid terminalId, Guid cashSessionId, Guid cashierId, DateTimeOffset now)
    {
        if (Status != SaleStatus.PartiallyPaid)
        {
            return SaleErrors.NotPartiallyPaid(Status);
        }

        if (string.IsNullOrWhiteSpace(ticketNumber))
        {
            return SaleErrors.TicketNumberRequired();
        }

        AddInstallment(plan, cashSessionId);
        Status = SaleStatus.Completed;
        TicketNumber = ticketNumber;
        RoundingAdjustment = plan.RoundingAdjustment;
        RegisterId = registerId;
        TerminalId = terminalId;
        CashSessionId = cashSessionId;
        CashierId = cashierId;
        CompletedAt = now;
        LastActivityAt = now;
        return Result.Success();
    }

    /// <summary>
    /// PARTIALLY_PAID to CANCELLED (PAG-03 RN-6): the captured payments become REFUNDED; the caller releases the reservation and returns the money.
    /// </summary>
    /// <param name="reason">Why the layaway is cancelled.</param>
    /// <param name="cancelledBy">Who cancels it.</param>
    /// <param name="now">The current instant.</param>
    /// <returns>Success, or SALE_NOT_PARTIALLY_PAID / a reason is required.</returns>
    public Result CancelLayaway(string? reason, Guid cancelledBy, DateTimeOffset now)
    {
        if (!SaleStatusRules.CanTransition(Status, SaleStatus.Cancelled))
        {
            return SaleErrors.NotPartiallyPaid(Status);
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return SaleErrors.CancelReasonRequired();
        }

        foreach (var payment in _payments.Where(payment => payment.Status == PaymentStatus.Captured))
        {
            var refunded = payment.Refund();
            if (refunded.IsFailure)
            {
                return refunded;
            }
        }

        Status = SaleStatus.Cancelled;
        CancelReason = reason.Trim();
        CancelledBy = cancelledBy;
        CancelledAt = now;
        LastActivityAt = now;
        return Result.Success();
    }

    private void AddInstallment(PaymentPlan plan, Guid cashSessionId)
    {
        var position = _payments.Count;
        foreach (var planned in plan.Payments)
        {
            _payments.Add(Payment.Create(Id, cashSessionId, planned, position++));
        }

        PaidTotal += plan.PaidTotal;
        ChangeTotal += plan.ChangeTotal;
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
            ? line.IsModifier ? SaleErrors.LineIsModifier() : line
            : SaleErrors.LineNotFound();
    }

    private List<Guid> ModifierIdsOf(SaleLine parent) =>
        [.. _lines.Where(candidate => candidate.ParentLineId == parent.Id).Select(candidate => candidate.ModifierOptionId ?? Guid.Empty).Order()];

    private void SetLineQuantity(SaleLine line, decimal quantity)
    {
        line.SetQuantity(quantity);
        foreach (var modifier in _lines.Where(candidate => candidate.ParentLineId == line.Id))
        {
            modifier.SetQuantity(quantity);
        }
    }

    private void RemoveWithModifiers(SaleLine line)
    {
        _lines.RemoveAll(candidate => candidate.ParentLineId == line.Id);
        _lines.Remove(line);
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
            ResetDocumentDiscount();
        }
    }

    private Result EnsureDocumentDiscountFree(DocDiscountSource wanted) =>
        HasDocumentDiscount && DocDiscountSource != wanted ? SaleErrors.DocumentDiscountTaken(DocDiscountSource) : Result.Success();

    private void PutDocumentDiscount(DiscountInput discount, DocDiscountSource source, string? reasonCode, int? points, Guid? couponId, string? couponCode)
    {
        DocDiscountType = discount.Kind;
        DocDiscountValue = discount.Value;
        DocDiscountReason = reasonCode;
        DocDiscountAuthorizedBy = null;
        DocDiscountSource = source;
        DocDiscountPoints = points;
        DocDiscountCouponId = couponId;
        DocDiscountCouponCode = couponCode;
    }

    private void ResetDocumentDiscount()
    {
        DocDiscountType = null;
        DocDiscountValue = null;
        DocDiscountReason = null;
        DocDiscountAuthorizedBy = null;
        DocDiscountSource = DocDiscountSource.Manual;
        DocDiscountPoints = null;
        DocDiscountCouponId = null;
        DocDiscountCouponCode = null;
    }
}
