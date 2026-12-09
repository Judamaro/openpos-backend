// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.OfflineSync;

/// <summary>
/// <see cref="ISaleSyncApplier"/>: applies a sale completed offline (OFF-02 RN-6 to RN-9) inside the transaction of the operation. The document of the
/// terminal is authoritative (ADR 0017, decision 2): it is validated for coherence, stored as charged and recalculated only to detect a conflict.
/// </summary>
/// <remarks>
/// Lock order: the row of the customer (<c>FOR UPDATE</c>, taken by the push before the operation runs through <c>ICustomerDirectory.LockForSaleAsync</c>), then
/// the cash session, the ticket number (register), the coupon, and the stock ledger last. The sale is a new row, so no existing sale is locked after the customer;
/// an online path (<c>CompleteSaleHandler</c>, a layaway payment, a void) locks its sale row before the customer, and a merge locks the sales of the duplicate
/// before the customers, so the two orders never cross.
/// </remarks>
internal sealed class SaleSyncApplier(
    PricingSettingsProvider pricing,
    ICatalogReader catalog,
    IPaymentMethodCatalog methods,
    IUserDirectory users,
    LineSpecFactory specs,
    ICashSyncApplier cash,
    ITicketBlockService blocks,
    ITicketNumberAllocator tickets,
    SaleCompletionSupport completion,
    SaleMarketingSettlement marketing,
    ICouponRepository coupons,
    ISaleRepository sales,
    ISalesUnitOfWork unitOfWork,
    ICurrencyLock currencyLock,
    IClock clock) : ISaleSyncApplier
{
    private const string ProvisionalPrefix = "OFF-";
    private static readonly TimeSpan SkewTolerance = TimeSpan.FromMinutes(5);

    /// <inheritdoc />
    public async Task<Result<SaleSyncOutcome>> ApplyAsync(OfflineSale sale, OfflineSaleContext context, CancellationToken cancellationToken = default)
    {
        var settings = await pricing.GetAsync(cancellationToken);
        if (settings.IsFailure)
        {
            return settings.Error;
        }

        var business = settings.Value;
        var valid = OfflineSaleValidator.Validate(sale, business.CurrencyMinorUnits, business.RoundingMode);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        if (await sales.ExistsAsync(sale.Id, cancellationToken))
        {
            return SaleErrors.OfflineInvalid("sale.id is already used by another sale");
        }

        var references = await CheckReferencesAsync(sale, cancellationToken);
        if (references.IsFailure)
        {
            return references.Error;
        }

        var inputs = await ResolvePaymentsAsync(sale, cancellationToken);
        if (inputs.IsFailure)
        {
            return inputs.Error;
        }

        // The sale was charged under the settings of the bundle: only an impossible adjustment is rejected, a different one than the current rule gives is a conflict.
        var rounding = OfflineSaleValidator.CheckCashRounding(sale, inputs.Value, business.CashRoundingIncrement, business.RoundingMode);
        if (rounding.IsFailure)
        {
            return rounding.Error;
        }

        // 1 cash session (locks it), 2 ticket number (locks the block or the register), 3 stock, 4 cash ledger.
        var session = await cash.ResolveSessionAsync(sale.CashSessionId, context.RegisterId, cancellationToken);
        if (session.IsFailure)
        {
            return session.Error;
        }

        var late = session.Value.Status == CashSessionState.Closed;
        var ticket = await TakeTicketAsync(sale, context, cancellationToken);
        if (ticket.IsFailure)
        {
            return ticket.Error;
        }

        var now = clock.UtcNow;
        var (issuedAt, skew) = CorrectIssuedAt(context);
        var profiles = await specs.ResolveManyAsync(sale.Lines.Select(line => line.VariantId), issuedAt, cancellationToken);

        // A coupon code the server does not know is applied as a plain discount: the terminal already charged it.
        var couponId = string.IsNullOrWhiteSpace(sale.CouponCode) ? null : (await coupons.FindByCodeAsync(sale.CouponCode.Trim(), cancellationToken))?.Id;
        var built = Build(sale, context, business, references.Value, inputs.Value, profiles, ticket.Value, couponId, issuedAt, skew, late, now);
        if (built.IsFailure)
        {
            return built.Error;
        }

        var document = built.Value;
        var conflicts = new List<SaleSyncConflict>();
        if (Recompute(sale, document, business, profiles, rounding.Value) is { } mismatch)
        {
            conflicts.Add(mismatch);
        }

        sales.Add(document);

        // The coupon (and the points) before the stock, as the online sale does, so two sales that share a coupon and a product cannot lock them in opposite orders.
        if (await marketing.SettleOfflineAsync(document, now, cancellationToken) is { } overuse)
        {
            conflicts.Add(new SaleSyncConflict(
                "COUPON_OVERUSE",
                new { coupon_code = document.DocDiscountCouponCode, sale_id = document.Id },
                new { reason = overuse == CouponInvalidReason.CustomerExhausted ? "CUSTOMER_EXHAUSTED" : "EXHAUSTED" }));
        }

        var stock = await completion.RecordStockAsync(document, cancellationToken);
        if (stock.IsFailure)
        {
            return stock.Error;
        }

        var recorded = await cash.RecordSalePaymentsAsync(
            document.CashSessionId,
            document.Id,
            [.. document.Payments.OrderBy(payment => payment.Position).Select(payment => new SalePaymentEntry(payment.MethodId, CompleteSaleHandler.ToContractKind(payment.Kind), payment.Amount, payment.TenderedAmount, payment.ChangeAmount))],
            context.TerminalId,
            cancellationToken);
        if (recorded.IsFailure)
        {
            return recorded.Error;
        }

        await currencyLock.LockOnFirstSaleAsync(cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await completion.PublishCompletedAsync(document, now, cancellationToken);
        return new SaleSyncOutcome(document.Id, document.TicketNumber!, document.ProvisionalTicketNumber, late, conflicts);
    }

    private static (DateTimeOffset IssuedAt, long? SkewMs) CorrectIssuedAt(OfflineSaleContext context)
    {
        // The skew is device minus server (OFF-01): above the tolerance the device time is moved back to the server time (RN-7).
        if (context.ClockSkewMs is { } skew && Math.Abs(skew) > SkewTolerance.TotalMilliseconds)
        {
            return (context.ClientCreatedAt.AddMilliseconds(-skew), skew);
        }

        return (context.ClientCreatedAt, null);
    }

    private async Task<Result<IReadOnlyDictionary<Guid, SellableVariant>>> CheckReferencesAsync(OfflineSale sale, CancellationToken cancellationToken)
    {
        var variants = await catalog.GetVariantsAsync([.. sale.Lines.Select(line => line.VariantId).Distinct()], cancellationToken);
        foreach (var line in sale.Lines)
        {
            // An archived variant still exists: the sale was made before it was archived. Only an unknown id is a broken document.
            if (!variants.ContainsKey(line.VariantId))
            {
                return SaleErrors.OfflineInvalid($"the variant {line.VariantId} does not exist");
            }
        }

        if (await users.GetAsync(sale.CashierId, cancellationToken) is null)
        {
            return SaleErrors.OfflineInvalid($"the cashier {sale.CashierId} does not exist");
        }

        return Result<IReadOnlyDictionary<Guid, SellableVariant>>.Success(variants);
    }

    private async Task<Result<IReadOnlyList<PaymentInput>>> ResolvePaymentsAsync(OfflineSale sale, CancellationToken cancellationToken)
    {
        var catalogue = (await methods.GetByIdsAsync(sale.Payments.Select(payment => payment.MethodId), cancellationToken)).ToDictionary(method => method.Id);
        var inputs = new List<PaymentInput>(sale.Payments.Count);
        for (var index = 0; index < sale.Payments.Count; index++)
        {
            var payment = sale.Payments[index];
            if (!catalogue.TryGetValue(payment.MethodId, out var method))
            {
                return SaleErrors.OfflineInvalid($"sale.payments[{index}]: the payment method does not exist");
            }

            if (method.Kind == PaymentMethodKind.StoreCredit || !string.IsNullOrWhiteSpace(method.PluginProvider))
            {
                return SaleErrors.OfflineInvalid($"sale.payments[{index}]: the payment method '{method.Name}' cannot be used offline");
            }

            var kind = PaymentResolver.ToKind(method.Kind);
            if (payment.CardBrand is not null && (kind != PaymentKind.Card || !PaymentResolver.TryParseBrand(payment.CardBrand, out _)))
            {
                return SaleErrors.OfflineInvalid($"sale.payments[{index}]: card_brand is only allowed on card payments and must be a known brand");
            }

            inputs.Add(new PaymentInput(
                payment.Id,
                method.Id,
                method.Code,
                method.Name,
                kind,
                method.RequiresReference,
                method.OpensDrawer,
                payment.Amount,
                kind == PaymentKind.Cash ? payment.Tendered : null,
                payment.Reference,
                CardBrand: payment.CardBrand is not null && PaymentResolver.TryParseBrand(payment.CardBrand, out var brand) ? brand : null,
                Last4: payment.Last4));
        }

        return inputs;
    }

    /// <summary>The number the sale carries: a number of a block of the terminal (consumed here), or the next consecutive number for a provisional one (RN-8).</summary>
    private async Task<Result<(string Number, string? Provisional)>> TakeTicketAsync(OfflineSale sale, OfflineSaleContext context, CancellationToken cancellationToken)
    {
        if (sale.TicketBlockId is { } blockId)
        {
            var consumed = await blocks.ConsumeAsync(context.TerminalId, blockId, sale.TicketNumber, cancellationToken);
            return consumed.IsFailure ? consumed.Error : (sale.TicketNumber, null);
        }

        if (!sale.TicketNumber.StartsWith(ProvisionalPrefix, StringComparison.Ordinal))
        {
            return Error.From(ErrorCodes.TicketNumberInvalid, detail: "A ticket number outside a block must be provisional (OFF-<terminal>-<seq>)");
        }

        var allocated = await tickets.AllocateAsync(context.RegisterId, cancellationToken);
        return (allocated.Formatted, sale.TicketNumber);
    }

    private static Result<Sale> Build(
        OfflineSale sale,
        OfflineSaleContext context,
        BusinessSettingsSnapshot business,
        IReadOnlyDictionary<Guid, SellableVariant> variants,
        IReadOnlyList<PaymentInput> inputs,
        IReadOnlyDictionary<Guid, TaxProfileSnapshot> profiles,
        (string Number, string? Provisional) ticket,
        Guid? couponId,
        DateTimeOffset issuedAt,
        long? skew,
        bool late,
        DateTimeOffset now)
    {
        var lines = new List<OfflineLineData>(sale.Lines.Count);
        foreach (var line in sale.Lines)
        {
            var variant = variants[line.VariantId];
            var spec = new LineSpec(variant.VariantId, variant.Sku, variant.DisplayName, line.UnitPrice, line.PriceOverridden, variant.SellBy, string.IsNullOrWhiteSpace(variant.Uom) ? null : variant.Uom, variant.NoDiscount, profiles[line.VariantId]);
            DiscountInput? discount = line.DiscountType is not null && OfflineSaleValidator.TryKind(line.DiscountType, out var kind) ? new DiscountInput(kind, line.DiscountValue!.Value) : null;
            var modifiers = (line.Modifiers ?? []).Select(modifier => new OfflineModifierData(modifier.Id, new ModifierSpec(modifier.OptionId, modifier.Name, modifier.UnitPrice), ToPriced(modifier.Figures))).ToList();
            lines.Add(new OfflineLineData(line.Id, spec, line.Quantity, discount, line.DiscountReasonCode, line.Note, ToPriced(line.Figures), modifiers));
        }

        OfflineDocumentDiscount? documentDiscount = null;
        if (sale.DocumentDiscount is { } wanted && OfflineSaleValidator.TryKind(wanted.Type, out var documentKind))
        {
            documentDiscount = new OfflineDocumentDiscount(new DiscountInput(documentKind, wanted.Value), string.IsNullOrWhiteSpace(sale.CouponCode) ? DocDiscountSource.Manual : DocDiscountSource.Coupon, wanted.ReasonCode, couponId, string.IsNullOrWhiteSpace(sale.CouponCode) ? null : sale.CouponCode.Trim());
        }

        var planned = inputs.Select(input => new PlannedPayment(input, input.Amount, input.TenderedAmount, input.TenderedAmount is { } tendered ? tendered - input.Amount : 0m)).ToList();
        return Sale.CreateOffline(new OfflineSaleData(
            new NewSale(sale.Id, context.BranchId, context.RegisterId, context.TerminalId, sale.CashSessionId, sale.CashierId, sale.CustomerId ?? CustomerIds.ConsumidorFinal, business.BaseCurrency, business.CurrencyMinorUnits, business.RoundingMode, business.PricesIncludeTax, true, context.ClientCreatedAt),
            issuedAt,
            now,
            ticket.Number,
            ticket.Provisional,
            sale.CatalogSnapshotVersion,
            late,
            skew,
            lines,
            documentDiscount,
            sale.Totals.Subtotal,
            sale.Totals.DiscountTotal,
            sale.Totals.TaxTotal,
            sale.Totals.Total,
            sale.Totals.RoundingAdjustment,
            sale.Note,
            planned));
    }

    private static PricedLine ToPriced(OfflineSaleFigures figures) =>
        new(
            string.Empty,
            figures.GrossAmount,
            figures.DiscountAmount,
            figures.DocumentDiscountShare,
            figures.GrossAmount - figures.DiscountAmount - figures.DocumentDiscountShare,
            figures.NetAmount,
            figures.TaxAmount,
            figures.Total,
            [.. figures.Taxes.Select(tax => new LineTaxResult(new TaxRuleInput(tax.TaxRateId, tax.Name, string.Equals(tax.Type, "PERCENT", StringComparison.OrdinalIgnoreCase) ? TaxRateType.Percent : TaxRateType.FixedPerUnit, tax.Rate, tax.IsCompound, tax.FiscalCode), tax.Base, tax.Amount))]);

    /// <summary>Prices the document again with the server engine, the unit prices and discounts of the terminal and the taxes valid at <c>issued_at</c> (RN-6).</summary>
    private static SaleSyncConflict? Recompute(OfflineSale sale, Sale document, BusinessSettingsSnapshot business, IReadOnlyDictionary<Guid, TaxProfileSnapshot> profiles, decimal expectedRoundingAdjustment)
    {
        var inputs = new List<PricingLineInput>();
        foreach (var line in sale.Lines)
        {
            var rules = profiles[line.VariantId].Rules;
            var source = document.Lines.First(candidate => candidate.Id == line.Id);
            DiscountInput? discount = line.DiscountType is not null && OfflineSaleValidator.TryKind(line.DiscountType, out var kind) ? new DiscountInput(kind, line.DiscountValue!.Value) : null;
            inputs.Add(new PricingLineInput(line.Id.ToString("N"), line.UnitPrice, line.Quantity, !source.NoDiscount, discount, rules));
            foreach (var modifier in line.Modifiers ?? [])
            {
                var child = document.Lines.First(candidate => candidate.IsModifier && candidate.ParentLineId == line.Id && candidate.ModifierOptionId == modifier.OptionId);
                inputs.Add(new PricingLineInput(child.Id.ToString("N"), modifier.UnitPrice, line.Quantity, !source.NoDiscount, null, modifier.UnitPrice == 0m ? [] : rules));
            }
        }

        DiscountInput? documentDiscount = sale.DocumentDiscount is { } wanted && OfflineSaleValidator.TryKind(wanted.Type, out var documentKind) ? new DiscountInput(documentKind, wanted.Value) : null;
        var result = PricingEngine.Calculate(new PricingRequest(inputs, documentDiscount, business.PricesIncludeTax, business.CurrencyMinorUnits, business.RoundingMode));
        var roundingDiffers = sale.Totals.RoundingAdjustment != expectedRoundingAdjustment;
        if (!roundingDiffers && result.Total == sale.Totals.Total && result.Subtotal == sale.Totals.Subtotal && result.TaxTotal == sale.Totals.TaxTotal)
        {
            return null;
        }

        // One conflict per sale: the cash rounding adjustment (the increment changed after the bundle was issued) travels in the same versions as the totals.
        return new SaleSyncConflict(
            "TOTALS_MISMATCH",
            new { sale_id = sale.Id, subtotal = Money(sale.Totals.Subtotal), tax_total = Money(sale.Totals.TaxTotal), total = Money(sale.Totals.Total), rounding_adjustment = Money(sale.Totals.RoundingAdjustment) },
            new { subtotal = Money(result.Subtotal), tax_total = Money(result.TaxTotal), total = Money(result.Total), rounding_adjustment = Money(expectedRoundingAdjustment), engine_version = result.EngineVersion });
    }

    private static string Money(decimal value) => value.ToString("F4", CultureInfo.InvariantCulture);
}
