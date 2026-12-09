// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.Loyalty;

/// <summary>Handlers of the loyalty program (CLI-03): the account view, the adjustments and the settings.</summary>
internal sealed class LoyaltyHandlers(
    ICustomerRepository customers,
    ILoyaltyRepository loyalty,
    ICustomersUnitOfWork unitOfWork,
    ICurrentActor actor,
    IAuditLog audit,
    IClock clock) :
    IQueryHandler<GetCustomerLoyaltyQuery, LoyaltyAccountDto>,
    ICommandHandler<AdjustCustomerLoyaltyCommand, LoyaltyMovementDto>,
    IQueryHandler<GetLoyaltySettingsQuery, LoyaltySettingsDto>,
    ICommandHandler<UpdateLoyaltySettingsCommand, LoyaltySettingsDto>
{
    /// <inheritdoc />
    public async Task<Result<LoyaltyAccountDto>> Handle(GetCustomerLoyaltyQuery query, CancellationToken cancellationToken)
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
        var rows = await loyalty.ListEntriesAsync(customer.Id, after, limit + 1, cancellationToken);
        var page = rows.Take(limit).ToList();
        var balance = (await loyalty.GetAccountAsync(customer.Id, cancellationToken))?.Balance ?? 0;
        var (settings, _) = await loyalty.GetSettingsAsync(cancellationToken);
        return new LoyaltyAccountDto(
            settings.Enabled,
            balance,
            settings.PointValue,
            LoyaltyRules.Value(Math.Max(balance, 0), settings.PointValue),
            settings.MinPointsToRedeem,
            [.. page.Select(LoyaltyEntryDto.From)],
            rows.Count > limit ? CursorCodec.Encode(new CreditEntryPosition(page[^1].Seq)) : null);
    }

    /// <inheritdoc />
    public async Task<Result<LoyaltyMovementDto>> Handle(AdjustCustomerLoyaltyCommand command, CancellationToken cancellationToken)
    {
        if (command.Points is 0 or < -LoyaltyRules.MaxPoints or > LoyaltyRules.MaxPoints)
        {
            return CustomerErrors.PointsAdjustmentInvalid();
        }

        if (string.IsNullOrWhiteSpace(command.Reason))
        {
            return Error.Validation("reason", "is required", "required");
        }

        if (command.Reason.Trim().Length > CreditRules.MaxTextLength)
        {
            return CustomerErrors.FieldTooLong("reason", CreditRules.MaxTextLength);
        }

        var account = await loyalty.LockAccountAsync(command.CustomerId, cancellationToken);
        if (account is null)
        {
            return CustomerErrors.NotFound();
        }

        if (account.IsSystem)
        {
            return CustomerErrors.LoyaltyCustomerRequired();
        }

        if (account.IsAnonymized || account.IsArchived)
        {
            return CustomerErrors.LoyaltyNotAllowed();
        }

        var newBalance = (long)account.Balance + command.Points;
        if (!LoyaltyRules.IsValidBalance(newBalance))
        {
            return CustomerErrors.PointsAdjustmentInvalid();
        }

        var balanceAfter = (int)newBalance;
        var entry = CustomerLoyaltyEntry.Adjustment(account.CustomerId, command.Points, balanceAfter, command.Reason);
        loyalty.Add(entry);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                "customers.loyalty.adjusted",
                "customer",
                account.CustomerId.ToString(),
                Before: new { balance = account.Balance },
                After: new { entry_id = entry.Id, points = command.Points, balance = balanceAfter, reason = entry.Note }),
            cancellationToken);
        return new LoyaltyMovementDto(LoyaltyEntryDto.From(entry), balanceAfter);
    }

    /// <inheritdoc />
    public async Task<Result<LoyaltySettingsDto>> Handle(GetLoyaltySettingsQuery query, CancellationToken cancellationToken)
    {
        var (settings, stored) = await loyalty.GetSettingsAsync(cancellationToken);
        return LoyaltySettingsDto.From(settings, stored);
    }

    /// <inheritdoc />
    public async Task<Result<LoyaltySettingsDto>> Handle(UpdateLoyaltySettingsCommand command, CancellationToken cancellationToken)
    {
        if (command.Enabled is null && command.AmountPerPoint is null && command.PointValue is null && command.MinPointsToRedeem is null)
        {
            return Error.Validation("enabled", "send enabled, amount_per_point, point_value or min_points_to_redeem", "required");
        }

        var settings = await loyalty.GetSettingsForUpdateAsync(cancellationToken);
        var before = Snapshot(settings);
        var updated = settings.Update(command.Enabled, command.AmountPerPoint, command.PointValue, command.MinPointsToRedeem, actor.UserId, clock.UtcNow);
        if (updated.IsFailure)
        {
            unitOfWork.DiscardChanges();
            return updated.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("loyalty.settings.updated", "loyalty_settings", "1", Before: before, After: Snapshot(settings)), cancellationToken);
        return LoyaltySettingsDto.From(settings, true);
    }

    private static object Snapshot(LoyaltySettings settings) =>
        new
        {
            enabled = settings.Enabled,
            amount_per_point = settings.AmountPerPoint.ToString("F4", System.Globalization.CultureInfo.InvariantCulture),
            point_value = settings.PointValue.ToString("F4", System.Globalization.CultureInfo.InvariantCulture),
            min_points_to_redeem = settings.MinPointsToRedeem,
        };
}
