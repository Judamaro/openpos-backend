// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Sales;

/// <summary>The purge result.</summary>
/// <param name="Discarded">The discarded.</param>
/// <param name="Deleted">The deleted.</param>
public sealed record PurgeResult(int Discarded, int Deleted)
{
    /// <summary>Gets the total.</summary>
    public int Total => Discarded + Deleted;
}

/// <summary>
/// POS-01 RN-7 and POS-02 RN-5: a DRAFT or PARKED sale with no activity for more than 24 hours becomes DISCARDED (with its lines, publishing <c>sale.discarded</c> with
/// reason EXPIRED) or, when it has no lines (only a DRAFT can), is deleted. Handles one batch; the job calls it until a batch comes back empty.
/// </summary>
/// <param name="BatchSize">The batch size.</param>
public sealed record PurgeStaleDraftsCommand(int BatchSize = 200) : ICommand<PurgeResult>;

/// <summary>Handler of the purge stale drafts request.</summary>
/// <param name="sales">The sales.</param>
/// <param name="unitOfWork">The unit of work.</param>
/// <param name="clock">The clock.</param>
/// <param name="events">The events.</param>
internal sealed class PurgeStaleDraftsHandler(ISaleRepository sales, ISalesUnitOfWork unitOfWork, IClock clock, IEventBus events)
    : ICommandHandler<PurgeStaleDraftsCommand, PurgeResult>
{
    public async Task<Result<PurgeResult>> Handle(PurgeStaleDraftsCommand command, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var ids = await sales.ClaimStaleDraftIdsAsync(now - Sale.DraftExpiry, command.BatchSize, cancellationToken);
        int discarded = 0, deleted = 0;
        foreach (var id in ids)
        {
            var sale = await sales.GetAsync(id, cancellationToken);
            if (sale is null || !SaleStatusRules.IsPurgeable(sale.Status))
            {
                continue;
            }

            if (sale.Lines.Count == 0)
            {
                sales.Remove(sale);
                deleted++;
                continue;
            }

            if (sale.DiscardStale(now).IsSuccess)
            {
                discarded++;
                await events.PublishAsync(
                    new SaleDiscarded(sale.Id, sale.BranchId, sale.RegisterId, sale.CashSessionId, sale.CashierId, sale.Lines.Count(line => !line.IsModifier), sale.Total, "EXPIRED"),
                    sale.BranchId,
                    cancellationToken);
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new PurgeResult(discarded, deleted);
    }
}
