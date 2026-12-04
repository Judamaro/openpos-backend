// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.Credit;

/// <summary>Handlers of the credit account of a customer (CLI-04): settings, adjustments, payments, the account view, the receipt and the customer list.</summary>
internal sealed class CreditHandlers(
    ICustomerRepository customers,
    ICustomerCreditRepository credit,
    ICustomersUnitOfWork unitOfWork,
    ICashSessionGateway cashGate,
    ICashLedger cashLedger,
    IPaymentMethodCatalog methods,
    ITerminalDirectory terminals,
    IBusinessSettingsReader business,
    IUserDirectory users,
    ICurrentActor actor,
    IPermissionEvaluator permissions,
    IAuditLog audit,
    IEventBus events) :
    ICommandHandler<SetCustomerCreditCommand, CreditSettingsDto>,
    ICommandHandler<AdjustCustomerCreditCommand, CreditMovementDto>,
    ICommandHandler<RecordCreditPaymentCommand, CreditMovementDto>,
    IQueryHandler<GetCustomerCreditQuery, CreditAccountDto>,
    IQueryHandler<GetCreditPaymentReceiptQuery, CreditPaymentReceiptDto>,
    IQueryHandler<ListCustomersQuery, CursorPage<CustomerListItemDto>>
{
    /// <inheritdoc />
    public async Task<Result<CreditSettingsDto>> Handle(SetCustomerCreditCommand command, CancellationToken cancellationToken)
    {
        var customer = await customers.GetAsync(command.CustomerId, cancellationToken);
        if (customer is null)
        {
            return CustomerErrors.NotFound();
        }

        var version = customer.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        var before = new { enabled = customer.CreditEnabled, limit = customer.CreditLimit };
        var changed = customer.SetCredit(command.Enabled, command.Limit);
        if (changed.IsFailure)
        {
            unitOfWork.DiscardChanges();
            return changed.Error;
        }

        var account = await credit.GetAccountAsync(customer.Id, cancellationToken);
        var balance = account?.Balance ?? 0m;
        if (before.enabled != customer.CreditEnabled || before.limit != customer.CreditLimit)
        {
            unitOfWork.SetExpectedVersion(customer, command.ExpectedVersion);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await audit.RecordAsync(
                new AuditEntry(
                    "customers.credit.settings_changed",
                    "customer",
                    customer.Id.ToString(),
                    Before: new { before.enabled, limit = Money(before.limit) },
                    After: new { enabled = customer.CreditEnabled, limit = Money(customer.CreditLimit) }),
                cancellationToken);
        }

        return new CreditSettingsDto(customer.Id, customer.CreditEnabled, customer.CreditLimit, balance, CreditRules.Available(customer.CreditEnabled, customer.CreditLimit, balance), customer.Version);
    }

    /// <inheritdoc />
    public async Task<Result<CreditMovementDto>> Handle(AdjustCustomerCreditCommand command, CancellationToken cancellationToken)
    {
        var account = await credit.LockAccountAsync(command.CustomerId, cancellationToken);
        if (account is null)
        {
            return CustomerErrors.NotFound();
        }

        var allowed = CreditRules.CheckAdjustment(account, command.Amount, command.Reason);
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        var balanceAfter = account.Balance + command.Amount;
        var entry = CustomerCreditEntry.Adjustment(account.CustomerId, command.Amount, balanceAfter, command.Reason!);
        credit.Add(entry);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                "customers.credit.adjusted",
                "customer",
                account.CustomerId.ToString(),
                Before: new { balance = Money(account.Balance) },
                After: new { entry_id = entry.Id, amount = Money(command.Amount), balance = Money(balanceAfter), reason = entry.Note }),
            cancellationToken);
        await events.PublishAsync(new CustomerCreditAdjusted(account.CustomerId, entry.Id, command.Amount, balanceAfter, entry.Note!), cancellationToken: cancellationToken);
        return new CreditMovementDto(CreditEntryDto.From(entry), balanceAfter, CreditRules.Available(account.Enabled, account.Limit, balanceAfter));
    }

    /// <inheritdoc />
    public async Task<Result<CreditMovementDto>> Handle(RecordCreditPaymentCommand command, CancellationToken cancellationToken)
    {
        if (actor.UserId is not { } cashierId)
        {
            return Error.From(ErrorCodes.Unauthenticated);
        }

        if (command.Amount <= 0m || !CreditRules.IsValidScale(command.Amount))
        {
            return CustomerErrors.CreditAmountInvalid();
        }

        if (command.Reference?.Length > CreditRules.MaxTextLength || command.Note?.Length > CreditRules.MaxTextLength)
        {
            return CustomerErrors.FieldTooLong(command.Reference?.Length > CreditRules.MaxTextLength ? "reference" : "note", CreditRules.MaxTextLength);
        }

        // The payment goes to the open session of the register of the terminal, under the same rule as a sale (shared sessions, CAJ-01 RN-4).
        if (actor.TerminalId is not { } terminalId || await terminals.GetAsync(terminalId, cancellationToken) is not { IsActive: true } terminal)
        {
            return Error.From(ErrorCodes.NoOpenCashSession, detail: "A payment on a credit account is received from a paired terminal: it determines the register and its cash session");
        }

        var open = await cashGate.GetOpenSessionForRegisterAsync(terminal.RegisterId, cancellationToken);
        if (open is null)
        {
            return Error.From(ErrorCodes.NoOpenCashSession, detail: "Open the cash session of the register before receiving a payment");
        }

        var session = await cashGate.EnsureCanSellAsync(open.Id, cashierId, permissions.Has(PermissionCodes.CashSessionUseShared), cancellationToken);
        if (session.IsFailure)
        {
            return session.Error;
        }

        var method = (await methods.GetByIdsAsync([command.MethodId], cancellationToken)).FirstOrDefault();
        var usable = CheckMethod(method, session.Value.BranchId, command.Reference);
        if (usable.IsFailure)
        {
            return usable.Error;
        }

        var account = await credit.LockAccountAsync(command.CustomerId, cancellationToken);
        if (account is null)
        {
            return CustomerErrors.NotFound();
        }

        var allowed = CreditRules.CheckPayment(account, command.Amount);
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        var balanceAfter = account.Balance - command.Amount;
        var paymentId = Guid.CreateVersion7();
        var recorded = await cashLedger.RecordCustomerCreditPaymentAsync(session.Value.Id, new CustomerCreditPaymentEntry(paymentId, method!.Id, method.Kind, command.Amount), cancellationToken);
        if (recorded.IsFailure)
        {
            return recorded.Error;
        }

        var entry = CustomerCreditEntry.Payment(paymentId, account.CustomerId, command.Amount, balanceAfter, method.Id, session.Value.Id, command.Reference, command.Note);
        credit.Add(entry);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                "customers.credit.payment_recorded",
                "customer",
                account.CustomerId.ToString(),
                Before: new { balance = Money(account.Balance) },
                After: new { payment_id = paymentId, amount = Money(command.Amount), balance = Money(balanceAfter), method_id = method.Id, cash_session_id = session.Value.Id }),
            cancellationToken);
        await events.PublishAsync(
            new CustomerCreditPaymentRecorded(account.CustomerId, paymentId, session.Value.Id, method.Id, command.Amount, balanceAfter, entry.Reference),
            terminal.BranchId,
            cancellationToken);
        return new CreditMovementDto(CreditEntryDto.From(entry), balanceAfter, CreditRules.Available(account.Enabled, account.Limit, balanceAfter));
    }

    /// <inheritdoc />
    public async Task<Result<CreditAccountDto>> Handle(GetCustomerCreditQuery query, CancellationToken cancellationToken)
    {
        if (await customers.GetAsync(query.CustomerId, cancellationToken) is not { } customer)
        {
            return CustomerErrors.NotFound();
        }

        long? after = null;
        if (!string.IsNullOrWhiteSpace(query.Cursor))
        {
            if (!CursorCodec.TryDecode<CreditEntryPosition>(query.Cursor, out var position))
            {
                return Error.Validation("cursor", "is not valid", "invalid");
            }

            after = position.Seq;
        }

        var limit = PageLimits.Normalize(query.Limit);
        var rows = await credit.ListEntriesAsync(customer.Id, after, limit + 1, cancellationToken);
        var page = rows.Take(limit).ToList();
        var balance = await credit.GetBalanceAsync(customer.Id, cancellationToken);
        return new CreditAccountDto(
            customer.CreditEnabled,
            customer.CreditLimit,
            balance,
            CreditRules.Available(customer.CreditEnabled, customer.CreditLimit, balance),
            [.. page.Select(CreditEntryDto.From)],
            rows.Count > limit ? CursorCodec.Encode(new CreditEntryPosition(page[^1].Seq)) : null);
    }

    /// <inheritdoc />
    public async Task<Result<CreditPaymentReceiptDto>> Handle(GetCreditPaymentReceiptQuery query, CancellationToken cancellationToken)
    {
        if (await customers.GetAsync(query.CustomerId, cancellationToken) is not { } customer)
        {
            return CustomerErrors.NotFound();
        }

        if (await credit.GetPaymentAsync(customer.Id, query.PaymentId, cancellationToken) is not { } payment)
        {
            return CustomerErrors.CreditPaymentNotFound();
        }

        var settings = await business.GetAsync(cancellationToken);
        if (settings is null)
        {
            return Error.From(ErrorCodes.SetupRequired);
        }

        var method = payment.PaymentMethodId is { } methodId ? (await methods.GetByIdsAsync([methodId], cancellationToken)).FirstOrDefault() : null;
        var cashier = payment.CreatedBy is { } createdBy ? await users.GetAsync(createdBy, cancellationToken) : null;
        return new CreditPaymentReceiptDto(
            payment.Id,
            new CreditReceiptBusiness(settings.LegalName, settings.TradeName, settings.TaxId, settings.Address, settings.City),
            new CreditReceiptCustomer(customer.Id, customer.FullName, customer.DocumentType, customer.DocumentNumber),
            method is null ? null : new CreditReceiptMethod(method.Id, method.Code, method.Name, KindName(method.Kind)),
            payment.Amount,
            payment.BalanceAfter + payment.Amount,
            payment.BalanceAfter,
            payment.Reference,
            payment.Note,
            cashier?.FullName,
            payment.CashSessionId,
            payment.CreatedAt,
            settings.Timezone,
            settings.Locale,
            settings.BaseCurrency,
            settings.CurrencySymbol,
            settings.CurrencyMinorUnits);
    }

    /// <inheritdoc />
    public async Task<Result<CursorPage<CustomerListItemDto>>> Handle(ListCustomersQuery query, CancellationToken cancellationToken)
    {
        string? afterName = null;
        Guid? afterId = null;
        if (!string.IsNullOrWhiteSpace(query.Cursor))
        {
            if (!CursorCodec.TryDecode<CustomerListPosition>(query.Cursor, out var position))
            {
                return Error.Validation("cursor", "is not valid", "invalid");
            }

            afterName = position.Name;
            afterId = position.Id;
        }

        var limit = PageLimits.Normalize(query.Limit);
        var rows = await credit.ListCustomersAsync(new CustomerListCriteria(CustomerSearchText.QueryTerms(query.Q), query.WithBalance, afterName, afterId, limit + 1), cancellationToken);
        var page = rows.Take(limit).ToList();
        return new CursorPage<CustomerListItemDto>(
            [.. page.Select(row => new CustomerListItemDto(row.Id, row.FullName, row.DocumentType, row.DocumentNumber, row.PhoneE164, row.Email, row.CreditEnabled, row.CreditLimit, row.Balance))],
            rows.Count > limit ? CursorCodec.Encode(new CustomerListPosition(page[^1].FullName, page[^1].Id)) : null);
    }

    private static Result CheckMethod(PaymentMethodInfo? method, Guid branchId, string? reference)
    {
        if (method is null)
        {
            return Error.Validation("method_id", "the payment method does not exist", "payment_method_unavailable");
        }

        if (!method.IsAvailableIn(branchId) || !string.IsNullOrWhiteSpace(method.PluginProvider))
        {
            return Error.Validation("method_id", $"the payment method '{method.Name}' is not available", "payment_method_unavailable");
        }

        if (method.Kind == PaymentMethodKind.StoreCredit)
        {
            return Error.Validation("method_id", "a payment on a credit account cannot be made with store credit", "payment_method_unavailable");
        }

        var trimmed = reference?.Trim() ?? string.Empty;
        if ((method.RequiresReference || method.Kind == PaymentMethodKind.Transfer) && trimmed.Length is < 4 or > 12)
        {
            return Error.Validation("reference", "is required (4 to 12 characters) for this payment method", "required");
        }

        return Result.Success();
    }

    private static string KindName(PaymentMethodKind kind) => kind == PaymentMethodKind.StoreCredit ? "STORE_CREDIT" : kind.ToString().ToUpperInvariant();

    private static string Money(decimal value) => value.ToString("F4", System.Globalization.CultureInfo.InvariantCulture);
}
