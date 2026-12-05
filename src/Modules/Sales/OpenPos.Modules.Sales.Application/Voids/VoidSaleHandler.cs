// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Voids;

/// <summary>
/// POS-06: voids a COMPLETED sale as a whole, atomically: status (the ticket number stays), stock (<c>SALE_VOID</c> movements at the original cost),
/// payments (REFUNDED), and cash (CASH refunds leave the drawer of the <b>current</b> open session; the rest is marked for manual refund in the
/// events). Authorization: <c>sales.void</c> (or an override), the <c>max_void_amount</c> of whoever authorizes, and <c>sales.void.closed_session</c>
/// when the sale belongs to a session that is no longer open.
/// </summary>
internal sealed class VoidSaleHandler(
    SaleLocker locker,
    ISalesUnitOfWork unitOfWork,
    IVoidReasonRepository reasons,
    IFiscalVoidHook fiscalHook,
    IInventoryLedger inventory,
    ICashLedger cashLedger,
    ICustomerCreditLedger customerCredit,
    SaleMarketingSettlement marketing,
    ICashSessionGateway cash,
    ITerminalDirectory terminals,
    ICurrentActor actor,
    IPermissionEvaluator permissions,
    IOverrideTokenConsumer overrideTokens,
    IAuditLog audit,
    IClock clock,
    IEventBus events,
    SaleViewBuilder view) :
    ICommandHandler<VoidSaleCommand, SaleDto>,
    IQueryHandler<ListVoidReasonsQuery, IReadOnlyList<VoidReasonDto>>
{
    public async Task<Result<IReadOnlyList<VoidReasonDto>>> Handle(ListVoidReasonsQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<VoidReasonDto>>.Success([.. (await reasons.ListAsync(query.ActiveOnly, cancellationToken)).Select(reason => new VoidReasonDto(reason.Code, reason.Name, reason.IsActive))]);

    public async Task<Result<SaleDto>> Handle(VoidSaleCommand command, CancellationToken cancellationToken)
    {
        if (actor.UserId is not { } actorId)
        {
            return SaleErrors.Unauthenticated();
        }

        if (string.IsNullOrWhiteSpace(command.ReasonCode))
        {
            return SaleErrors.VoidReasonRequired();
        }

        var reasonCode = command.ReasonCode.Trim().ToUpperInvariant();
        var reason = await reasons.FindAsync(reasonCode, cancellationToken);
        if (reason is not { IsActive: true })
        {
            return SaleErrors.UnknownVoidReason(command.ReasonCode.Trim());
        }

        var loaded = await locker.LoadLockedAsync(command.SaleId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var sale = loaded.Value;
        if (sale.Status != SaleStatus.Completed)
        {
            return SaleErrors.NotVoidable(sale.Status);
        }

        var authorizer = await AuthorizeAsync(sale, cancellationToken);
        if (authorizer.IsFailure)
        {
            return authorizer.Error;
        }

        var ownSession = await cash.GetSessionAsync(sale.CashSessionId, cancellationToken);
        var sessionIsOpen = ownSession is { Status: CashSessionState.Open };
        if (!sessionIsOpen)
        {
            var closedAllowed = await EnsureClosedSessionAllowedAsync(cancellationToken);
            if (closedAllowed.IsFailure)
            {
                return closedAllowed.Error;
            }
        }

        var now = clock.UtcNow;
        var hook = await fiscalHook.BeforeVoidAsync(new FiscalVoidContext(sale.Id, sale.TicketNumber!, sale.Total, reasonCode), cancellationToken);
        if (hook.IsFailure)
        {
            return hook.Error;
        }

        var reversed = await inventory.ReverseSaleAsync(sale.Id, cancellationToken);
        if (reversed.IsFailure)
        {
            return reversed.Error;
        }

        // CLI-04 RN-4: the STORE_CREDIT part of the sale is reversed in the customer ledger.
        if (sale.Payments.Any(payment => payment.Status == PaymentStatus.Captured && payment.Kind == PaymentKind.StoreCredit))
        {
            var creditReversed = await customerCredit.ReverseSaleChargeAsync(sale.Id, cancellationToken);
            if (creditReversed.IsFailure)
            {
                return creditReversed.Error;
            }
        }

        // CLI-03 RN-4 and RN-6: the points earned are reversed, the points redeemed are given back and the use of the coupon is released.
        var marketingReversed = await marketing.ReverseAsync(sale, now, cancellationToken);
        if (marketingReversed.IsFailure)
        {
            return marketingReversed.Error;
        }

        var cashRefunds = sale.Payments
            .Where(payment => payment.Status == PaymentStatus.Captured && payment.Kind == PaymentKind.Cash)
            .Select(payment => new SaleRefundEntry(payment.MethodId, PaymentMethodKind.Cash, payment.Amount))
            .ToList();
        Guid? refundSessionId = null;
        if (cashRefunds.Count > 0)
        {
            var target = sessionIsOpen ? sale.CashSessionId : await CurrentOpenSessionAsync(cancellationToken);
            if (target is null)
            {
                return SaleErrors.NoOpenCashSession();
            }

            var recorded = await cashLedger.RecordSaleRefundAsync(target.Value, sale.Id, cashRefunds, cancellationToken);
            if (recorded.IsFailure)
            {
                return recorded.Error;
            }

            refundSessionId = target;
        }

        var voided = sale.Void(reasonCode, command.Note, actorId, authorizer.Value, now);
        if (voided.IsFailure)
        {
            return voided.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                "sale.voided",
                "sale",
                sale.Id.ToString(),
                After: new { sale.TicketNumber, total = sale.Total, reason_code = reasonCode, note = sale.VoidNote, cashier_id = sale.CashierId, refund_session_id = refundSessionId },
                AuthorizedBy: authorizer.Value != actorId ? authorizer.Value : null,
                BranchId: sale.BranchId),
            cancellationToken);
        await events.PublishAsync(SaleEventFactory.Voided(sale, refundSessionId), sale.BranchId, cancellationToken);
        foreach (var payment in sale.Payments.OrderBy(payment => payment.Position))
        {
            await events.PublishAsync(
                new PaymentRefunded(
                    payment.Id,
                    sale.Id,
                    sale.TicketNumber!,
                    sale.BranchId,
                    sale.CashSessionId,
                    payment.MethodId,
                    payment.MethodCode,
                    ReceiptBuilder.KindName(payment.Kind),
                    sale.Currency,
                    payment.Amount,
                    payment.Kind is not (PaymentKind.Cash or PaymentKind.StoreCredit),
                    payment.Kind == PaymentKind.Cash ? refundSessionId : null,
                    now),
                sale.BranchId,
                cancellationToken);
        }

        return await view.BuildAsync(sale, cancellationToken);
    }

    /// <summary>
    /// <c>sales.void</c> or an override, then the void limit of whoever authorizes: the actor's own <c>max_void_amount</c> when he holds the
    /// permission, the supervisor's when an override token is used. An actor who holds the permission but whose limit is lower may still bring a
    /// token of a supervisor with a higher limit. Returns who authorized the void.
    /// </summary>
    private async Task<Result<Guid>> AuthorizeAsync(Sale sale, CancellationToken cancellationToken)
    {
        var decision = await permissions.RequireOrOverrideAsync(PermissionCodes.SalesVoid, cancellationToken);
        if (decision.IsFailure)
        {
            return decision.Error;
        }

        var viaOverride = decision.Value.ViaOverride;
        var limits = viaOverride ? actor.OverrideGrant?.AuthorizerLimits ?? new RoleLimits(0m, 0m) : actor.RoleLimits;
        var authorizedBy = decision.Value.AuthorizedBy ?? actor.UserId!.Value;
        if (limits.MaxVoidAmount is not { } limit || sale.Total <= limit)
        {
            return authorizedBy;
        }

        if (viaOverride || string.IsNullOrWhiteSpace(actor.OverrideToken))
        {
            return SaleErrors.VoidAmountAboveLimit(limit, sale.Total);
        }

        var grant = await overrideTokens.ConsumeAsync(actor.OverrideToken, PermissionCodes.SalesVoid, cancellationToken);
        if (grant.IsFailure)
        {
            return grant.Error;
        }

        actor.GrantOverride(grant.Value);
        var higher = grant.Value.AuthorizerLimits ?? new RoleLimits(0m, 0m);
        return higher.MaxVoidAmount is { } higherLimit && sale.Total > higherLimit
            ? SaleErrors.VoidAmountAboveLimit(higherLimit, sale.Total)
            : grant.Value.AuthorizedBy;
    }

    /// <summary>
    /// POS-06 RN-3: a sale of a closed session needs <c>sales.void.closed_session</c>. One override token covers one permission, so it cannot cover
    /// both this and <c>sales.void</c>: a closed-session void is done by a user who holds the permission himself.
    /// </summary>
    private async Task<Result> EnsureClosedSessionAllowedAsync(CancellationToken cancellationToken)
    {
        if (permissions.Has(PermissionCodes.SalesVoidClosedSession))
        {
            return Result.Success();
        }

        if (actor.OverrideGrant is not null)
        {
            return SaleErrors.VoidSessionClosed();
        }

        var decision = await permissions.RequireOrOverrideAsync(PermissionCodes.SalesVoidClosedSession, cancellationToken);
        return decision.IsSuccess
            ? Result.Success()
            : decision.Error.Code == ErrorCodes.Forbidden ? SaleErrors.VoidSessionClosed() : decision.Error;
    }

    private async Task<Guid?> CurrentOpenSessionAsync(CancellationToken cancellationToken)
    {
        if (actor.TerminalId is not { } terminalId || await terminals.GetAsync(terminalId, cancellationToken) is not { IsActive: true } terminal)
        {
            return null;
        }

        return (await cash.GetOpenSessionForRegisterAsync(terminal.RegisterId, cancellationToken))?.Id;
    }
}
