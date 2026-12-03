// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Sales;

/// <summary>One portion of a line in a part of a split.</summary>
/// <param name="LineId">The line of the original sale.</param>
/// <param name="Quantity">The quantity assigned to the part.</param>
public sealed record SplitLineInput(Guid LineId, decimal Quantity);

/// <summary>One part of a split request.</summary>
/// <param name="Lines">The portions.</param>
public sealed record SplitPartInput(IReadOnlyList<SplitLineInput> Lines);

/// <summary>POST /sales/{id}/split (POS-05): the DRAFT becomes SPLIT and the 2-10 parts become DRAFT child sales; replays by <c>Idempotency-Key</c>.</summary>
/// <param name="SaleId">The sale identifier.</param>
/// <param name="ExpectedVersion">The expected version.</param>
/// <param name="Parts">The parts.</param>
/// <param name="IdempotencyKey">The idempotency key.</param>
public sealed record SplitSaleCommand(Guid SaleId, int ExpectedVersion, IReadOnlyList<SplitPartInput> Parts, string? IdempotencyKey)
    : ICommand<IReadOnlyList<SaleDto>>, IIdempotentCommand;

/// <summary>Handler of the split sale request: the original sale and its children change in the single transaction of the dispatcher.</summary>
/// <param name="access">The access.</param>
/// <param name="sales">The sales.</param>
/// <param name="unitOfWork">The unit of work.</param>
/// <param name="cash">The cash.</param>
/// <param name="view">The view.</param>
/// <param name="actor">The actor.</param>
/// <param name="permissions">The permissions.</param>
/// <param name="clock">The clock.</param>
/// <param name="events">The events.</param>
internal sealed class SplitSaleHandler(
    SaleAccess access,
    ISaleRepository sales,
    ISalesUnitOfWork unitOfWork,
    ICashSessionGateway cash,
    SaleViewBuilder view,
    ICurrentActor actor,
    IPermissionEvaluator permissions,
    IClock clock,
    IEventBus events) : ICommandHandler<SplitSaleCommand, IReadOnlyList<SaleDto>>
{
    public async Task<Result<IReadOnlyList<SaleDto>>> Handle(SplitSaleCommand command, CancellationToken cancellationToken)
    {
        if (actor.UserId is not { } cashierId)
        {
            return SaleErrors.Unauthenticated();
        }

        var loaded = await access.LoadForUpdateAsync(command.SaleId, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var sale = loaded.Value;
        var session = await cash.EnsureCanSellAsync(sale.CashSessionId, cashierId, permissions.Has(PermissionCodes.CashSessionUseShared), cancellationToken);
        if (session.IsFailure)
        {
            return session.Error;
        }

        var parts = command.Parts.Select(part => new SplitPart([.. part.Lines.Select(line => new SplitLineQuantity(line.LineId, line.Quantity))])).ToList();
        var split = sale.Split(parts, cashierId, clock.UtcNow);
        if (split.IsFailure)
        {
            return split.Error;
        }

        foreach (var child in split.Value)
        {
            sales.Add(child);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await events.PublishAsync(
            new SaleSplit(sale.Id, sale.BranchId, sale.RegisterId, sale.CashSessionId, cashierId, sale.SplitInto),
            sale.BranchId,
            cancellationToken);

        var dtos = new List<SaleDto>(split.Value.Count);
        foreach (var child in split.Value)
        {
            dtos.Add(await view.BuildAsync(child, cancellationToken));
        }

        return dtos;
    }
}
