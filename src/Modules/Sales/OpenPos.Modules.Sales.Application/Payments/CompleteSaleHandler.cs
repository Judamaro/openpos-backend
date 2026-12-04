// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Payments;

/// <summary>
/// Completes a sale (PAG-01, PAG-02, PAG-05, INV-02) in the single transaction of the dispatcher. The order matters: everything that can fail for a
/// business reason runs before the ticket number is taken, so a rejected sale consumes no number (the ticket sequence has no gaps).
/// </summary>
/// <remarks>
/// 1 lock and version, 2 cash session gate, 3 payment methods, 4 tax re-resolution at <c>issued_at = now</c>, 5 payment plan (cash rounding and change),
/// 6 stock, 7 ticket number, 8 cash ledger, 9 currency lock, 10 complete, 11 events. Any failure rolls the whole transaction back.
/// </remarks>
internal sealed class CompleteSaleHandler(
    SaleAccess access,
    ISalesUnitOfWork unitOfWork,
    ICashSessionGateway cashGate,
    ICashLedger cashLedger,
    ICustomerCreditLedger customerCredit,
    LineSpecFactory specs,
    PaymentResolver paymentResolver,
    PricingSettingsProvider pricing,
    SaleCompletionSupport completion,
    SaleMarketingSettlement marketing,
    ITicketNumberAllocator tickets,
    ICurrencyLock currencyLock,
    ICurrentActor actor,
    IPermissionEvaluator permissions,
    IClock clock,
    SaleViewBuilder view) : ICommandHandler<CompleteSaleCommand, SaleDto>
{
    public async Task<Result<SaleDto>> Handle(CompleteSaleCommand command, CancellationToken cancellationToken)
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

        var inputs = await paymentResolver.ResolveAsync(sale.BranchId, command.Payments, cancellationToken);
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

        if (command.Note is not null)
        {
            var noted = sale.SetNote(command.Note, now);
            if (noted.IsFailure)
            {
                return noted.Error;
            }
        }

        var plan = PaymentPlanner.Plan(sale.Total, settings.Value.CashRoundingIncrement, sale.RoundingModeSnapshot, inputs.Value);
        if (plan.IsFailure)
        {
            return plan.Error;
        }

        // CLI-04 RN-3: what is paid with STORE_CREDIT is charged to the customer, under the row lock of the customer account, in this transaction.
        var storeCredit = plan.Value.Payments.Where(planned => planned.Input.Kind == PaymentKind.StoreCredit).Sum(planned => planned.Amount);
        if (storeCredit > 0m)
        {
            var charged = await customerCredit.ChargeSaleAsync(sale.CustomerId, sale.Id, storeCredit, cancellationToken);
            if (charged.IsFailure)
            {
                return charged.Error;
            }
        }

        // CLI-03: points and coupon are redeemed again under their locks and the points of the sale are earned, before the ticket number is taken.
        var settled = await marketing.SettleAsync(sale, storeCredit, now, cancellationToken);
        if (settled.IsFailure)
        {
            return settled.Error;
        }

        var stock = await completion.RecordStockAsync(sale, cancellationToken);
        if (stock.IsFailure)
        {
            return stock.Error;
        }

        var ticket = await tickets.AllocateAsync(sale.RegisterId, cancellationToken);
        var payments = plan.Value.Payments.Select((planned, index) => Payment.Create(sale.Id, sale.CashSessionId, planned, index)).ToList();

        var recorded = await cashLedger.RecordSalePaymentsAsync(
            sale.CashSessionId,
            sale.Id,
            [.. payments.Select(payment => new SalePaymentEntry(payment.MethodId, ToContractKind(payment.Kind), payment.Amount, payment.TenderedAmount, payment.ChangeAmount))],
            cancellationToken: cancellationToken);
        if (recorded.IsFailure)
        {
            return recorded.Error;
        }

        await currencyLock.LockOnFirstSaleAsync(cancellationToken);

        var completed = sale.Complete(ticket.Formatted, plan.Value.RoundingAdjustment, plan.Value.PaidTotal, plan.Value.ChangeTotal, now, payments);
        if (completed.IsFailure)
        {
            return completed.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await completion.PublishCompletedAsync(sale, now, cancellationToken);
        return await view.BuildAsync(sale, cancellationToken);
    }

    internal static PaymentMethodKind ToContractKind(PaymentKind kind) => Enum.Parse<PaymentMethodKind>(kind.ToString());
}
