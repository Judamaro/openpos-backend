// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Discounts;

/// <summary>PUT /sales/{id}/lines/{line_id}/discount (POS-03). Above the role limit it needs <c>sales.discount.apply_above_limit</c> or an override token.</summary>
/// <param name="SaleId">The sale identifier.</param>
/// <param name="LineId">The line identifier.</param>
/// <param name="ExpectedVersion">The expected version.</param>
/// <param name="Type">The type.</param>
/// <param name="Value">The value.</param>
/// <param name="ReasonCode">The reason code.</param>
[Audited(PermissionCodes.SalesDiscountApplyAboveLimit)]
public sealed record SetLineDiscountCommand(Guid SaleId, Guid LineId, int ExpectedVersion, DiscountKind Type, decimal Value, string? ReasonCode) : ICommand<SaleDto>;

/// <summary>Command: clear line discount.</summary>
/// <param name="SaleId">The sale identifier.</param>
/// <param name="LineId">The line identifier.</param>
/// <param name="ExpectedVersion">The expected version.</param>
public sealed record ClearLineDiscountCommand(Guid SaleId, Guid LineId, int ExpectedVersion) : ICommand<SaleDto>;

/// <summary>PUT /sales/{id}/discount: the document discount, prorated over the discountable lines.</summary>
/// <param name="SaleId">The sale identifier.</param>
/// <param name="ExpectedVersion">The expected version.</param>
/// <param name="Type">The type.</param>
/// <param name="Value">The value.</param>
/// <param name="ReasonCode">The reason code.</param>
[Audited(PermissionCodes.SalesDiscountApplyAboveLimit)]
public sealed record SetDocumentDiscountCommand(Guid SaleId, int ExpectedVersion, DiscountKind Type, decimal Value, string? ReasonCode) : ICommand<SaleDto>;

/// <summary>Command: clear document discount.</summary>
/// <param name="SaleId">The sale identifier.</param>
/// <param name="ExpectedVersion">The expected version.</param>
public sealed record ClearDocumentDiscountCommand(Guid SaleId, int ExpectedVersion) : ICommand<SaleDto>;

/// <summary>Validates the set line discount command.</summary>
internal sealed class SetLineDiscountCommandValidator : AbstractValidator<SetLineDiscountCommand>
{
    /// <summary>Set line discount command validator.</summary>
    /// <returns>The result.</returns>
    public SetLineDiscountCommandValidator()
    {
        RuleFor(command => command.Value).GreaterThan(0m);
        RuleFor(command => command.ReasonCode).MaximumLength(40);
    }
}

/// <summary>Validates the set document discount command.</summary>
internal sealed class SetDocumentDiscountCommandValidator : AbstractValidator<SetDocumentDiscountCommand>
{
    /// <summary>Set document discount command validator.</summary>
    /// <returns>The result.</returns>
    public SetDocumentDiscountCommandValidator()
    {
        RuleFor(command => command.Value).GreaterThan(0m);
        RuleFor(command => command.ReasonCode).MaximumLength(40);
    }
}

/// <summary>Handlers of the discount requests.</summary>
/// <param name="access">The access.</param>
/// <param name="unitOfWork">The unit of work.</param>
/// <param name="reasons">The reasons.</param>
/// <param name="settings">The settings.</param>
/// <param name="limits">The limits.</param>
/// <param name="view">The view.</param>
/// <param name="actor">The actor.</param>
/// <param name="clock">The clock.</param>
/// <param name="audit">The audit.</param>
/// <param name="events">The events.</param>
internal sealed class DiscountHandlers(
    SaleAccess access,
    ISalesUnitOfWork unitOfWork,
    IDiscountReasonRepository reasons,
    IBusinessSettingsReader settings,
    DiscountLimitPolicy limits,
    SaleViewBuilder view,
    ICurrentActor actor,
    IClock clock,
    IAuditLog audit,
    IEventBus events) :
    ICommandHandler<SetLineDiscountCommand, SaleDto>,
    ICommandHandler<ClearLineDiscountCommand, SaleDto>,
    ICommandHandler<SetDocumentDiscountCommand, SaleDto>,
    ICommandHandler<ClearDocumentDiscountCommand, SaleDto>
{
    public async Task<Result<SaleDto>> Handle(SetLineDiscountCommand command, CancellationToken cancellationToken)
    {
        var loaded = await access.LoadForUpdateAsync(command.SaleId, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var sale = loaded.Value;
        var reason = await ValidateReasonAsync(command.ReasonCode, cancellationToken);
        if (reason.IsFailure)
        {
            return reason.Error;
        }

        var line = sale.Lines.FirstOrDefault(line => line.Id == command.LineId);
        var discount = new DiscountInput(command.Type, command.Value);
        var applied = sale.SetLineDiscount(command.LineId, discount, reason.Value, clock.UtcNow);
        if (applied.IsFailure)
        {
            return applied.Error;
        }

        line ??= sale.Lines.First(line => line.Id == command.LineId);
        var authorization = await limits.AuthorizeAsync(sale, [line], cancellationToken);
        if (authorization.IsFailure)
        {
            return authorization.Error;
        }

        if (authorization.Value.LimitExceeded)
        {
            sale.AuthorizeLineDiscount(line.Id, authorization.Value.AuthorizedBy!.Value);
            await RecordOverrideAsync(sale, line.Id, "LINE", discount, reason.Value, authorization.Value, cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await view.BuildAsync(sale, cancellationToken);
    }

    public async Task<Result<SaleDto>> Handle(ClearLineDiscountCommand command, CancellationToken cancellationToken)
    {
        var loaded = await access.LoadForUpdateAsync(command.SaleId, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var cleared = loaded.Value.ClearLineDiscount(command.LineId, clock.UtcNow);
        if (cleared.IsFailure)
        {
            return cleared.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await view.BuildAsync(loaded.Value, cancellationToken);
    }

    public async Task<Result<SaleDto>> Handle(SetDocumentDiscountCommand command, CancellationToken cancellationToken)
    {
        var loaded = await access.LoadForUpdateAsync(command.SaleId, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var sale = loaded.Value;
        var reason = await ValidateReasonAsync(command.ReasonCode, cancellationToken);
        if (reason.IsFailure)
        {
            return reason.Error;
        }

        var discount = new DiscountInput(command.Type, command.Value);
        var applied = sale.SetDocumentDiscount(discount, reason.Value, clock.UtcNow);
        if (applied.IsFailure)
        {
            return applied.Error;
        }

        var authorization = await limits.AuthorizeAsync(sale, sale.Lines.Where(line => line.DocumentDiscountShare > 0), cancellationToken);
        if (authorization.IsFailure)
        {
            return authorization.Error;
        }

        if (authorization.Value.LimitExceeded)
        {
            sale.AuthorizeDocumentDiscount(authorization.Value.AuthorizedBy!.Value);
            await RecordOverrideAsync(sale, null, "DOCUMENT", discount, reason.Value, authorization.Value, cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await view.BuildAsync(sale, cancellationToken);
    }

    public async Task<Result<SaleDto>> Handle(ClearDocumentDiscountCommand command, CancellationToken cancellationToken)
    {
        var loaded = await access.LoadForUpdateAsync(command.SaleId, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var cleared = loaded.Value.ClearDocumentDiscount(clock.UtcNow);
        if (cleared.IsFailure)
        {
            return cleared.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await view.BuildAsync(loaded.Value, cancellationToken);
    }

    /// <summary>POS-03 RN-5: a reason of the catalog when <c>require_discount_reason</c> is on (default); a given reason is always validated.</summary>
    private async Task<Result<string?>> ValidateReasonAsync(string? reasonCode, CancellationToken cancellationToken)
    {
        var code = string.IsNullOrWhiteSpace(reasonCode) ? null : reasonCode.Trim().ToUpperInvariant();
        if (code is null)
        {
            var snapshot = await settings.GetAsync(cancellationToken);
            return snapshot?.RequireDiscountReason ?? true
                ? SaleErrors.DiscountReasonRequired()
                : Result<string?>.Success(null);
        }

        var reason = await reasons.FindAsync(code, cancellationToken);
        return reason is { IsActive: true }
            ? Result<string?>.Success(code)
            : SaleErrors.UnknownDiscountReason(reasonCode!.Trim());
    }

    private async Task RecordOverrideAsync(Sale sale, Guid? lineId, string scope, DiscountInput discount, string? reasonCode, DiscountAuthorization authorization, CancellationToken cancellationToken)
    {
        await audit.RecordAsync(
            new AuditEntry(
                "sale.discount.above_limit_applied",
                "sale",
                sale.Id.ToString(),
                After: new
                {
                    scope,
                    line_id = lineId,
                    type = discount.Kind.ToString().ToUpperInvariant(),
                    value = discount.Value,
                    reason_code = reasonCode,
                    effective_percent = authorization.EffectivePercent,
                    limit_percent = authorization.LimitPercent,
                },
                AuthorizedBy: authorization.AuthorizedBy,
                BranchId: sale.BranchId),
            cancellationToken);
        await events.PublishAsync(
            new SaleDiscountApplied(
                sale.Id,
                sale.BranchId,
                lineId,
                scope,
                discount.Kind.ToString().ToUpperInvariant(),
                discount.Value,
                reasonCode,
                authorization.EffectivePercent,
                authorization.LimitPercent,
                actor.UserId ?? Guid.Empty,
                authorization.AuthorizedBy!.Value,
                authorization.ViaOverrideToken),
            sale.BranchId,
            cancellationToken);
    }
}
