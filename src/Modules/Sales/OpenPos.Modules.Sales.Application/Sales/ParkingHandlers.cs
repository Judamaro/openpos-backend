// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Sales;

/// <summary>POST /sales/{id}/park (POS-02 RN-1): DRAFT to PARKED with an optional label of at most 40 characters.</summary>
/// <param name="SaleId">The sale identifier.</param>
/// <param name="ExpectedVersion">The expected version.</param>
/// <param name="Label">The label.</param>
public sealed record ParkSaleCommand(Guid SaleId, int ExpectedVersion, string? Label) : ICommand<SaleDto>;

/// <summary>POST /sales/{id}/resume (POS-02 RN-2): PARKED to DRAFT from a terminal of the same register; the resuming cashier takes the sale.</summary>
/// <param name="SaleId">The sale identifier.</param>
/// <param name="ExpectedVersion">The expected version.</param>
public sealed record ResumeSaleCommand(Guid SaleId, int ExpectedVersion) : ICommand<SaleDto>;

/// <summary>Validates the park sale command.</summary>
internal sealed class ParkSaleCommandValidator : AbstractValidator<ParkSaleCommand>
{
    /// <summary>Park sale command validator.</summary>
    /// <returns>The result.</returns>
    public ParkSaleCommandValidator() =>
        RuleFor(command => command.Label).MaximumLength(Sale.MaxParkLabelLength).WithName("label");
}

/// <summary>
/// Handlers of the parking requests. The limit of parked sales per register is race-safe: parking takes the parking lock of the register (an
/// advisory lock held until the transaction ends) before it counts, so two sales parked at the same time cannot both slip under the limit.
/// </summary>
/// <param name="access">The access.</param>
/// <param name="sales">The sales.</param>
/// <param name="unitOfWork">The unit of work.</param>
/// <param name="terminals">The terminals.</param>
/// <param name="cash">The cash.</param>
/// <param name="view">The view.</param>
/// <param name="actor">The actor.</param>
/// <param name="permissions">The permissions.</param>
/// <param name="clock">The clock.</param>
internal sealed class ParkingHandlers(
    SaleAccess access,
    ISaleRepository sales,
    ISalesUnitOfWork unitOfWork,
    ITerminalDirectory terminals,
    ICashSessionGateway cash,
    SaleViewBuilder view,
    ICurrentActor actor,
    IPermissionEvaluator permissions,
    IClock clock) :
    ICommandHandler<ParkSaleCommand, SaleDto>,
    ICommandHandler<ResumeSaleCommand, SaleDto>
{
    public async Task<Result<SaleDto>> Handle(ParkSaleCommand command, CancellationToken cancellationToken)
    {
        if (actor.UserId is not { } userId)
        {
            return SaleErrors.Unauthenticated();
        }

        var loaded = await access.LoadForUpdateAsync(command.SaleId, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var sale = loaded.Value;
        await sales.LockRegisterParkingAsync(sale.RegisterId, cancellationToken);
        var parked = await sales.CountParkedAsync(sale.RegisterId, cancellationToken);
        var result = sale.Park(command.Label, userId, parked, clock.UtcNow);
        if (result.IsFailure)
        {
            return result.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await view.BuildAsync(sale, cancellationToken);
    }

    public async Task<Result<SaleDto>> Handle(ResumeSaleCommand command, CancellationToken cancellationToken)
    {
        if (actor.UserId is not { } cashierId)
        {
            return SaleErrors.Unauthenticated();
        }

        if (actor.TerminalId is not { } terminalId || await terminals.GetAsync(terminalId, cancellationToken) is not { IsActive: true } terminal)
        {
            return SaleErrors.TerminalRequired();
        }

        var loaded = await access.LoadForUpdateAsync(command.SaleId, command.ExpectedVersion, cancellationToken, requireDraft: false);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var sale = loaded.Value;
        var resumable = sale.EnsureResumableFrom(terminal.RegisterId);
        if (resumable.IsFailure)
        {
            return resumable.Error;
        }

        var session = await cash.EnsureCanSellAsync(sale.CashSessionId, cashierId, permissions.Has(PermissionCodes.CashSessionUseShared), cancellationToken);
        if (session.IsFailure)
        {
            return session.Error;
        }

        var resumed = sale.Resume(terminal.RegisterId, cashierId, clock.UtcNow);
        if (resumed.IsFailure)
        {
            return resumed.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await view.BuildAsync(sale, cancellationToken);
    }
}
