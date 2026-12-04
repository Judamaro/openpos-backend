// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Layaway;

/// <summary>
/// The layaway ("separado", PAG-03): start with a deposit (stock reserved, prices frozen), receive payments in any open cash session of the branch (the last one
/// completes the sale with the same stock, ticket, cash and event logic as <c>complete</c>), and cancel with a refund. Everything runs in the single
/// transaction of the dispatcher, so a failure rolls back the sale, the reservation, the stock and the cash lines together.
/// </summary>
internal sealed class LayawayHandlers(
    SaleAccess access,
    ISalesUnitOfWork unitOfWork,
    ICashSessionGateway cashGate,
    ICashLedger cashLedger,
    ICustomerCreditLedger customerCredit,
    ICustomerDirectory customers,
    IPaymentMethodCatalog paymentMethods,
    LineSpecFactory specs,
    PaymentResolver paymentResolver,
    PricingSettingsProvider pricing,
    ISalesSettingsStore salesSettings,
    SaleCompletionSupport completion,
    SaleMarketingSettlement marketing,
    IInventoryLedger inventory,
    ITicketNumberAllocator tickets,
    ICurrencyLock currencyLock,
    ITerminalDirectory terminals,
    ICurrentActor actor,
    IPermissionEvaluator permissions,
    IAuditLog audit,
    IClock clock,
    IEventBus events,
    SaleViewBuilder view) :
    ICommandHandler<StartLayawayCommand, SaleDto>,
    ICommandHandler<AddLayawayPaymentsCommand, SaleDto>,
    ICommandHandler<CancelLayawayCommand, SaleDto>
{
    public async Task<Result<SaleDto>> Handle(StartLayawayCommand command, CancellationToken cancellationToken)
    {
        if (actor.UserId is not { } cashierId)
        {
            return SaleErrors.Unauthenticated();
        }

        var loaded = await access.LoadForUpdateAsync(command.SaleId, command.ExpectedVersion, cancellationToken, requireDraft: false);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var sale = loaded.Value;
        if (!sale.IsEditable)
        {
            return SaleErrors.NotEditable(sale.Status);
        }

        if (sale.Lines.Count == 0)
        {
            return SaleErrors.Empty();
        }

        // The points or the coupon are only redeemed at completion: a discount that can expire or run out meanwhile would leave the last payment failing.
        if (sale.HasDocumentDiscount && sale.DocDiscountSource is DocDiscountSource.Loyalty or DocDiscountSource.Coupon)
        {
            return SaleErrors.LayawayDiscountNotAllowed();
        }

        var customer = await customers.GetAsync(sale.CustomerId, cancellationToken);
        if (customer is null or { IsSystem: true })
        {
            return SaleErrors.LayawayCustomerRequired();
        }

        var session = await cashGate.EnsureCanSellAsync(sale.CashSessionId, cashierId, permissions.Has(PermissionCodes.CashSessionUseShared), cancellationToken);
        if (session.IsFailure)
        {
            return session.Error;
        }

        var settings = await pricing.GetAsync(cancellationToken);
        if (settings.IsFailure)
        {
            return settings.Error;
        }

        var inputs = await ResolveAsync(sale.BranchId, command.Payments, cancellationToken);
        if (inputs.IsFailure)
        {
            return inputs.Error;
        }

        var now = clock.UtcNow;
        var profiles = await specs.ResolveManyAsync(sale.Lines.Select(line => line.VariantId), now, cancellationToken);
        var repriced = sale.Reprice(profiles, now, now);
        if (repriced.IsFailure)
        {
            return repriced.Error;
        }

        var planned = PaymentPlanner.PlanInstallment(sale.Total, 0m, settings.Value.CashRoundingIncrement, sale.RoundingModeSnapshot, inputs.Value);
        if (planned.IsFailure)
        {
            return planned.Error;
        }

        if (planned.Value.CompletesSale)
        {
            return SaleErrors.LayawayFullyPaid();
        }

        var layaway = (await salesSettings.GetAsync(cancellationToken)).Settings;
        var minimum = LayawayRules.MinimumDeposit(sale.Total, layaway.LayawayMinDepositPercent, sale.MinorUnits);
        if (planned.Value.Plan.PaidTotal < minimum)
        {
            return SaleErrors.DepositTooLow(minimum, planned.Value.Plan.PaidTotal, layaway.LayawayMinDepositPercent);
        }

        if (command.ExpiresAt is { } requested && requested > now.AddDays(LayawayRules.MaxDays))
        {
            return SaleErrors.ExpiryTooFar(LayawayRules.MaxDays);
        }

        var expiresAt = command.ExpiresAt ?? LayawayRules.DefaultExpiry(now, layaway.LayawayDays);
        var started = sale.StartLayaway(planned.Value.Plan, sale.CashSessionId, expiresAt, now);
        if (started.IsFailure)
        {
            return started.Error;
        }

        // The stock of the lines and of the modifier consumptions is reserved, under the same negative-stock rules as a sale (INSUFFICIENT_STOCK).
        var (stockRequest, _, _) = await completion.PlanStockAsync(sale, cancellationToken);
        var reserved = await inventory.ReserveSaleAsync(stockRequest, cancellationToken);
        if (reserved.IsFailure)
        {
            return reserved.Error;
        }

        var recorded = await RecordCashAsync(sale.CashSessionId, sale, 0, cancellationToken);
        if (recorded.IsFailure)
        {
            return recorded.Error;
        }

        await currencyLock.LockOnFirstSaleAsync(cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await events.PublishAsync(
            new SaleLayawayCreated(
                sale.Id,
                sale.BranchId,
                sale.RegisterId,
                sale.CashSessionId,
                sale.CashierId,
                sale.CustomerId,
                sale.Currency,
                sale.Total,
                sale.PaidTotal,
                sale.LayawayBalance,
                expiresAt,
                Payments(sale, 0)),
            sale.BranchId,
            cancellationToken);
        return await view.BuildAsync(sale, cancellationToken);
    }

    public async Task<Result<SaleDto>> Handle(AddLayawayPaymentsCommand command, CancellationToken cancellationToken)
    {
        if (actor.UserId is not { } cashierId)
        {
            return SaleErrors.Unauthenticated();
        }

        var loaded = await access.LoadForUpdateAsync(command.SaleId, command.ExpectedVersion, cancellationToken, requireDraft: false);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var sale = loaded.Value;
        if (sale.Status != SaleStatus.PartiallyPaid)
        {
            return SaleErrors.NotPartiallyPaid(sale.Status);
        }

        // The payments land in the open session of the register of the caller's terminal, whichever register of the branch it is (RN-3, RN-4).
        var receiving = await ReceivingSessionAsync(sale.BranchId, cashierId, cancellationToken);
        if (receiving.IsFailure)
        {
            return receiving.Error;
        }

        var (terminal, session) = receiving.Value;
        var settings = await pricing.GetAsync(cancellationToken);
        if (settings.IsFailure)
        {
            return settings.Error;
        }

        var inputs = await ResolveAsync(sale.BranchId, command.Payments, cancellationToken);
        if (inputs.IsFailure)
        {
            return inputs.Error;
        }

        var planned = PaymentPlanner.PlanInstallment(sale.Total, sale.PaidTotal, settings.Value.CashRoundingIncrement, sale.RoundingModeSnapshot, inputs.Value);
        if (planned.IsFailure)
        {
            return planned.Error;
        }

        var now = clock.UtcNow;
        var firstPosition = sale.Payments.Count;
        if (planned.Value.CompletesSale)
        {
            // CLI-03: the points of the sale are earned (a layaway holds no points or coupon discount), under the lock of the customer, which is taken
            // before the stock as in complete.
            var settled = await marketing.SettleAsync(sale, 0m, now, cancellationToken);
            if (settled.IsFailure)
            {
                return settled.Error;
            }

            // The reservation is released before the movements, so they see the stock as available; a failure rolls the release back with everything else.
            var released = await inventory.ReleaseSaleReservationAsync(sale.Id, cancellationToken);
            if (released.IsFailure)
            {
                return released.Error;
            }

            var stock = await completion.RecordStockAsync(sale, cancellationToken);
            if (stock.IsFailure)
            {
                return stock.Error;
            }

            // The ticket comes from the register where the last payment is received, after everything that can fail for a business reason.
            var ticket = await tickets.AllocateAsync(terminal.RegisterId, cancellationToken);
            var completed = sale.CompleteLayaway(ticket.Formatted, planned.Value.Plan, terminal.RegisterId, terminal.TerminalId, session.Id, cashierId, now);
            if (completed.IsFailure)
            {
                return completed.Error;
            }
        }
        else
        {
            var added = sale.AddLayawayPayments(planned.Value.Plan, session.Id, now);
            if (added.IsFailure)
            {
                return added.Error;
            }
        }

        var recorded = await RecordCashAsync(session.Id, sale, firstPosition, cancellationToken);
        if (recorded.IsFailure)
        {
            return recorded.Error;
        }

        await currencyLock.LockOnFirstSaleAsync(cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var isCompleted = sale.Status == SaleStatus.Completed;
        await events.PublishAsync(
            new SaleLayawayPaymentRecorded(
                sale.Id,
                sale.BranchId,
                session.Id,
                cashierId,
                sale.CustomerId,
                sale.Currency,
                sale.Total,
                sale.PaidTotal,
                isCompleted ? 0m : sale.LayawayBalance,
                isCompleted,
                sale.TicketNumber,
                Payments(sale, firstPosition)),
            sale.BranchId,
            cancellationToken);
        if (isCompleted)
        {
            await completion.PublishCompletedAsync(sale, now, cancellationToken);
        }

        return await view.BuildAsync(sale, cancellationToken);
    }

    public async Task<Result<SaleDto>> Handle(CancelLayawayCommand command, CancellationToken cancellationToken)
    {
        if (actor.UserId is not { } actorId)
        {
            return SaleErrors.Unauthenticated();
        }

        if (string.IsNullOrWhiteSpace(command.Reason))
        {
            return SaleErrors.CancelReasonRequired();
        }

        var loaded = await access.LoadForUpdateAsync(command.SaleId, command.ExpectedVersion, cancellationToken, requireDraft: false);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var sale = loaded.Value;
        if (sale.Status != SaleStatus.PartiallyPaid)
        {
            return SaleErrors.NotPartiallyPaid(sale.Status);
        }

        // Whatever the refund, the layaway is cancelled from a register of its branch.
        var branchCheck = await RequireBranchTerminalAsync(sale.BranchId, "A layaway can only be cancelled from a register of the branch of the sale", cancellationToken);
        if (branchCheck.IsFailure)
        {
            return branchCheck.Error;
        }

        var toStoreCredit = false;
        if (command.RefundMethodId is { } methodId)
        {
            var method = (await paymentMethods.GetByIdsAsync([methodId], cancellationToken)).FirstOrDefault();
            if (method is null || !method.IsActive)
            {
                return Error.Validation("refund_method_id", "the payment method does not exist or is not active", "invalid");
            }

            switch (method.Kind)
            {
                case PaymentMethodKind.StoreCredit:
                    toStoreCredit = true;
                    break;
                case PaymentMethodKind.Cash:
                    break;
                default:
                    return Error.From(ErrorCodes.MethodNotAllowed, detail: "refund_method_id: only a CASH or a STORE_CREDIT method can refund a layaway");
            }
        }

        var captured = sale.Payments.Where(payment => payment.Status == PaymentStatus.Captured).ToList();
        var paid = captured.Sum(payment => payment.Amount);
        var cashPaid = captured.Where(payment => payment.Kind == PaymentKind.Cash).Sum(payment => payment.Amount);
        var cashRefunded = 0m;
        var creditRefunded = 0m;
        var manual = 0m;
        Guid? refundSessionId = null;

        if (toStoreCredit)
        {
            // The whole amount paid becomes credit of the customer: it needs credit enabled and takes no limit check.
            var credited = await customerCredit.CreditCancelledLayawayAsync(sale.CustomerId, sale.Id, paid, cancellationToken);
            if (credited.IsFailure)
            {
                return credited.Error;
            }

            creditRefunded = paid;
        }
        else
        {
            manual = paid - cashPaid;
            if (cashPaid > 0m)
            {
                var receiving = await ReceivingSessionAsync(sale.BranchId, actorId, cancellationToken);
                if (receiving.IsFailure)
                {
                    return receiving.Error;
                }

                var refunds = captured
                    .Where(payment => payment.Kind == PaymentKind.Cash)
                    .Select(payment => new SaleRefundEntry(payment.MethodId, PaymentMethodKind.Cash, payment.Amount))
                    .ToList();
                var recorded = await cashLedger.RecordSaleRefundAsync(receiving.Value.Session.Id, sale.Id, refunds, cancellationToken);
                if (recorded.IsFailure)
                {
                    return recorded.Error;
                }

                refundSessionId = receiving.Value.Session.Id;
                cashRefunded = cashPaid;
            }
        }

        var released = await inventory.ReleaseSaleReservationAsync(sale.Id, cancellationToken);
        if (released.IsFailure)
        {
            return released.Error;
        }

        var now = clock.UtcNow;
        var cancelled = sale.CancelLayaway(command.Reason, actorId, now);
        if (cancelled.IsFailure)
        {
            return cancelled.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        var authorizedBy = actor.OverrideGrant?.AuthorizedBy;
        await audit.RecordAsync(
            new AuditEntry(
                "sale.layaway.cancelled",
                "sale",
                sale.Id.ToString(),
                Before: new { status = "PARTIALLY_PAID", paid = Money(paid) },
                After: new
                {
                    status = "CANCELLED",
                    reason = sale.CancelReason,
                    refund_method = toStoreCredit ? "STORE_CREDIT" : "CASH",
                    cash_refunded = Money(cashRefunded),
                    store_credit_refunded = Money(creditRefunded),
                    manual_refund_amount = Money(manual),
                    refund_session_id = refundSessionId,
                },
                AuthorizedBy: authorizedBy is { } by && by != actorId ? by : null,
                BranchId: sale.BranchId),
            cancellationToken);
        await events.PublishAsync(
            new SaleLayawayCancelled(
                sale.Id,
                sale.BranchId,
                sale.CustomerId,
                sale.Currency,
                sale.Total,
                paid,
                toStoreCredit ? "STORE_CREDIT" : "CASH",
                cashRefunded,
                creditRefunded,
                manual,
                refundSessionId,
                sale.CancelReason!,
                actorId,
                authorizedBy,
                now),
            sale.BranchId,
            cancellationToken);
        return await view.BuildAsync(sale, cancellationToken);
    }

    private static string Money(decimal value) => value.ToString("0.0000", CultureInfo.InvariantCulture);

    /// <summary>Resolves the payments and rejects STORE_CREDIT: a layaway is paid with money, not with credit (PAG-03 RN-1).</summary>
    private async Task<Result<IReadOnlyList<PaymentInput>>> ResolveAsync(Guid branchId, IReadOnlyList<PaymentRequest> payments, CancellationToken cancellationToken)
    {
        var inputs = await paymentResolver.ResolveAsync(branchId, payments, cancellationToken);
        if (inputs.IsFailure)
        {
            return inputs;
        }

        for (var index = 0; index < inputs.Value.Count; index++)
        {
            if (inputs.Value[index].Kind == PaymentKind.StoreCredit)
            {
                return SaleErrors.MethodNotAllowed(index, "a layaway cannot be paid with store credit");
            }
        }

        return inputs;
    }

    /// <summary>The open session of the register of the caller's terminal, in the branch of the sale, under the same rules as a sale (shared sessions, CAJ-01 RN-4).</summary>
    private async Task<Result<(TerminalInfo Terminal, CashSessionInfo Session)>> ReceivingSessionAsync(Guid branchId, Guid cashierId, CancellationToken cancellationToken)
    {
        var branchTerminal = await RequireBranchTerminalAsync(branchId, "A layaway can only be paid in a register of the branch of the sale", cancellationToken);
        if (branchTerminal.IsFailure)
        {
            return branchTerminal.Error;
        }

        var terminal = branchTerminal.Value;
        var open = await cashGate.GetOpenSessionForRegisterAsync(terminal.RegisterId, cancellationToken);
        if (open is null)
        {
            return SaleErrors.NoOpenCashSession();
        }

        var allowed = await cashGate.EnsureCanSellAsync(open.Id, cashierId, permissions.Has(PermissionCodes.CashSessionUseShared), cancellationToken);
        return allowed.IsFailure ? allowed.Error : (terminal, allowed.Value);
    }

    /// <summary>The active terminal of the caller, which must belong to the branch of the sale (TERMINAL_REQUIRED, SALE_REGISTER_MISMATCH).</summary>
    private async Task<Result<TerminalInfo>> RequireBranchTerminalAsync(Guid branchId, string mismatchDetail, CancellationToken cancellationToken)
    {
        if (actor.TerminalId is not { } terminalId || await terminals.GetAsync(terminalId, cancellationToken) is not { IsActive: true } terminal)
        {
            return SaleErrors.TerminalRequired();
        }

        return terminal.BranchId != branchId
            ? Error.From(ErrorCodes.SaleRegisterMismatch, detail: mismatchDetail)
            : terminal;
    }

    /// <summary>Records the payments of the sale from <paramref name="firstPosition"/> on in the session that received them.</summary>
    private Task<Result> RecordCashAsync(Guid sessionId, Sale sale, int firstPosition, CancellationToken cancellationToken) =>
        cashLedger.RecordSalePaymentsAsync(
            sessionId,
            sale.Id,
            [.. sale.Payments.OrderBy(payment => payment.Position).Skip(firstPosition).Select(payment => new SalePaymentEntry(payment.MethodId, CompleteSaleHandler.ToContractKind(payment.Kind), payment.Amount, payment.TenderedAmount, payment.ChangeAmount))],
            firstPosition,
            cancellationToken);

    private static IReadOnlyList<SaleCompletedPayment> Payments(Sale sale, int firstPosition) =>
        [
            .. sale.Payments.OrderBy(payment => payment.Position).Skip(firstPosition).Select(payment => new SaleCompletedPayment(
                payment.Id,
                payment.MethodId,
                payment.MethodCode,
                payment.MethodName,
                ReceiptBuilder.KindName(payment.Kind),
                payment.Amount,
                payment.TenderedAmount,
                payment.ChangeAmount,
                payment.Reference,
                payment.Status.ToString().ToUpperInvariant())),
        ];
}
