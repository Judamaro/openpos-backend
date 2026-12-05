// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Layaway;

/// <summary>GET and PATCH /settings/sales (PAG-03 RN-7): the layaway rules.</summary>
internal sealed class SalesSettingsHandlers(ISalesSettingsStore store, ICurrentActor actor, IAuditLog audit, IClock clock) :
    IQueryHandler<GetSalesSettingsQuery, SalesSettingsDto>,
    ICommandHandler<UpdateSalesSettingsCommand, SalesSettingsDto>
{
    public async Task<Result<SalesSettingsDto>> Handle(GetSalesSettingsQuery query, CancellationToken cancellationToken)
    {
        var (settings, stored) = await store.GetAsync(cancellationToken);
        return SalesSettingsDto.From(settings, stored);
    }

    public async Task<Result<SalesSettingsDto>> Handle(UpdateSalesSettingsCommand command, CancellationToken cancellationToken)
    {
        if (command.LayawayMinDepositPercent is null && command.LayawayDays is null)
        {
            return Error.Validation("layaway_min_deposit_percent", "send layaway_min_deposit_percent or layaway_days", "required");
        }

        var settings = await store.GetForUpdateAsync(cancellationToken);
        var before = new { layaway_min_deposit_percent = settings.LayawayMinDepositPercent.ToString("0.0000", CultureInfo.InvariantCulture), layaway_days = settings.LayawayDays };
        var updated = settings.Update(command.LayawayMinDepositPercent, command.LayawayDays, actor.UserId, clock.UtcNow);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        await store.SaveAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                "sales.settings.updated",
                "sales_settings",
                "1",
                Before: before,
                After: new { layaway_min_deposit_percent = settings.LayawayMinDepositPercent.ToString("0.0000", CultureInfo.InvariantCulture), layaway_days = settings.LayawayDays }),
            cancellationToken);
        return SalesSettingsDto.From(settings, true);
    }
}
