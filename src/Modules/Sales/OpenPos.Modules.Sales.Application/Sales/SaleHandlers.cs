// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Sales;

/// <summary>POST /sales (POS-01 RN-1): a DRAFT in the open cash session of the terminal's register. The client may send its own id (UUIDv7).</summary>
/// <param name="Id">The id.</param>
/// <param name="CustomerId">The customer identifier.</param>
/// <param name="OfflineOrigin">The offline origin.</param>
/// <param name="ClientCreatedAt">The client created at.</param>
/// <param name="IdempotencyKey">The idempotency key.</param>
public sealed record CreateSaleCommand([property: ClientGeneratedId] Guid? Id, Guid? CustomerId, bool OfflineOrigin, DateTimeOffset? ClientCreatedAt, string? IdempotencyKey)
    : ICommand<SaleDto>, IIdempotentCommand;

/// <summary>Query: get sale.</summary>
/// <param name="Id">The id.</param>
public sealed record GetSaleQuery(Guid Id) : IQuery<SaleDto>;

/// <summary>Command: set sale customer.</summary>
/// <param name="SaleId">The sale identifier.</param>
/// <param name="ExpectedVersion">The expected version.</param>
/// <param name="CustomerId">The customer identifier.</param>
public sealed record SetSaleCustomerCommand(Guid SaleId, int ExpectedVersion, Guid CustomerId) : ICommand<SaleDto>;

/// <summary>DRAFT to DISCARDED; publishes <c>sale.discarded</c>.</summary>
/// <param name="SaleId">The sale identifier.</param>
/// <param name="ExpectedVersion">The expected version.</param>
public sealed record DiscardSaleCommand(Guid SaleId, int ExpectedVersion) : ICommand<SaleDto>;

/// <summary>Query: list discount reasons.</summary>
/// <param name="ActiveOnly">The active only.</param>
public sealed record ListDiscountReasonsQuery(bool ActiveOnly) : IQuery<IReadOnlyList<DiscountReasonDto>>;

/// <summary>Validates the create sale command.</summary>
internal sealed class CreateSaleCommandValidator : AbstractValidator<CreateSaleCommand>
{
    /// <summary>Create sale command validator.</summary>
    /// <returns>The result.</returns>
    public CreateSaleCommandValidator()
    {
        RuleFor(command => command.Id).NotEqual(Guid.Empty).When(command => command.Id is not null);
        RuleFor(command => command.CustomerId).NotEqual(Guid.Empty).When(command => command.CustomerId is not null);
    }
}

/// <summary>Handlers of the sale requests.</summary>
/// <param name="sales">The sales.</param>
/// <param name="reasons">The reasons.</param>
/// <param name="unitOfWork">The unit of work.</param>
/// <param name="terminals">The terminals.</param>
/// <param name="cash">The cash.</param>
/// <param name="customers">The customers.</param>
/// <param name="pricing">The pricing.</param>
/// <param name="access">The access.</param>
/// <param name="view">The view.</param>
/// <param name="actor">The actor.</param>
/// <param name="permissions">The permissions.</param>
/// <param name="clock">The clock.</param>
/// <param name="events">The events.</param>
internal sealed class SaleHandlers(
    ISaleRepository sales,
    IDiscountReasonRepository reasons,
    ISalesUnitOfWork unitOfWork,
    ITerminalDirectory terminals,
    ICashSessionGateway cash,
    ICustomerDirectory customers,
    PricingSettingsProvider pricing,
    SaleAccess access,
    SaleViewBuilder view,
    ICurrentActor actor,
    IPermissionEvaluator permissions,
    IClock clock,
    IEventBus events) :
    ICommandHandler<CreateSaleCommand, SaleDto>,
    IQueryHandler<GetSaleQuery, SaleDto>,
    ICommandHandler<SetSaleCustomerCommand, SaleDto>,
    ICommandHandler<DiscardSaleCommand, SaleDto>,
    IQueryHandler<ListDiscountReasonsQuery, IReadOnlyList<DiscountReasonDto>>
{
    public async Task<Result<SaleDto>> Handle(CreateSaleCommand command, CancellationToken cancellationToken)
    {
        if (actor.UserId is not { } cashierId)
        {
            return SaleErrors.Unauthenticated();
        }

        if (actor.TerminalId is not { } terminalId || await terminals.GetAsync(terminalId, cancellationToken) is not { IsActive: true } terminal)
        {
            return SaleErrors.TerminalRequired();
        }

        var open = await cash.GetOpenSessionForRegisterAsync(terminal.RegisterId, cancellationToken);
        if (open is null)
        {
            return SaleErrors.NoOpenCashSession();
        }

        var allowed = await cash.EnsureCanSellAsync(open.Id, cashierId, permissions.Has(PermissionCodes.CashSessionUseShared), cancellationToken);
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        var settings = await pricing.GetAsync(cancellationToken);
        if (settings.IsFailure)
        {
            return settings.Error;
        }

        if (command.Id is { } requestedId && await sales.ExistsAsync(requestedId, cancellationToken))
        {
            return SaleErrors.IdTaken();
        }

        var customerId = command.CustomerId ?? CustomerIds.ConsumidorFinal;
        if (command.CustomerId is not null)
        {
            var customer = await ValidateCustomerAsync(customerId, cancellationToken);
            if (customer.IsFailure)
            {
                return customer.Error;
            }
        }

        var created = Sale.Create(
            new NewSale(
                command.Id,
                terminal.BranchId,
                terminal.RegisterId,
                terminal.TerminalId,
                open.Id,
                cashierId,
                customerId,
                settings.Value.BaseCurrency,
                settings.Value.CurrencyMinorUnits,
                settings.Value.RoundingMode,
                settings.Value.PricesIncludeTax,
                command.OfflineOrigin,
                command.ClientCreatedAt),
            clock.UtcNow);
        if (created.IsFailure)
        {
            return created.Error;
        }

        sales.Add(created.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await view.BuildAsync(created.Value, cancellationToken);
    }

    public async Task<Result<SaleDto>> Handle(GetSaleQuery query, CancellationToken cancellationToken)
    {
        var sale = await sales.GetAsync(query.Id, cancellationToken);
        return sale is null ? SaleErrors.SaleNotFound() : await view.BuildAsync(sale, cancellationToken);
    }

    public async Task<Result<SaleDto>> Handle(SetSaleCustomerCommand command, CancellationToken cancellationToken)
    {
        var loaded = await access.LoadForUpdateAsync(command.SaleId, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var customer = await ValidateCustomerAsync(command.CustomerId, cancellationToken);
        if (customer.IsFailure)
        {
            return customer.Error;
        }

        var changed = loaded.Value.SetCustomer(command.CustomerId, clock.UtcNow);
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await view.BuildAsync(loaded.Value, cancellationToken);
    }

    public async Task<Result<SaleDto>> Handle(DiscardSaleCommand command, CancellationToken cancellationToken)
    {
        var loaded = await access.LoadForUpdateAsync(command.SaleId, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var sale = loaded.Value;
        var discarded = sale.Discard(clock.UtcNow);
        if (discarded.IsFailure)
        {
            return discarded.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await events.PublishAsync(
            new SaleDiscarded(sale.Id, sale.BranchId, sale.RegisterId, sale.CashSessionId, sale.CashierId, sale.Lines.Count(line => !line.IsModifier), sale.Total, "MANUAL"),
            sale.BranchId,
            cancellationToken);
        return await view.BuildAsync(sale, cancellationToken);
    }

    public async Task<Result<IReadOnlyList<DiscountReasonDto>>> Handle(ListDiscountReasonsQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<DiscountReasonDto>>.Success([.. (await reasons.ListAsync(query.ActiveOnly, cancellationToken)).Select(reason => new DiscountReasonDto(reason.Code, reason.Name, reason.IsActive))]);

    private async Task<Result> ValidateCustomerAsync(Guid customerId, CancellationToken cancellationToken)
    {
        var customer = await customers.GetAsync(customerId, cancellationToken);
        if (customer is null)
        {
            return SaleErrors.CustomerNotFound();
        }

        if (customer.IsAnonymized)
        {
            return SaleErrors.CustomerAnonymized();
        }

        return customer.IsArchived ? SaleErrors.CustomerArchived() : Result.Success();
    }
}
