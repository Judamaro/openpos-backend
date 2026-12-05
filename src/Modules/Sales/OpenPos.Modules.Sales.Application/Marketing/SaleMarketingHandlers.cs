// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Marketing;

/// <summary>
/// Applies and removes the LOYALTY and COUPON document discounts of a DRAFT (CLI-03 RN-3 and RN-6). Neither is subject to the discount limit of the
/// role nor needs a reason, but both respect the lines that do not accept discounts and the rule of one document discount per sale (RN-7). Nothing is
/// consumed here: points and uses are taken when the sale completes.
/// </summary>
internal sealed class SaleMarketingHandlers(
    SaleAccess access,
    ISalesUnitOfWork unitOfWork,
    ICouponRepository coupons,
    ICustomerLoyaltyLedger loyalty,
    SaleViewBuilder view,
    IClock clock) :
    ICommandHandler<SetSaleLoyaltyCommand, SaleDto>,
    ICommandHandler<ClearSaleLoyaltyCommand, SaleDto>,
    ICommandHandler<SetSaleCouponCommand, SaleDto>,
    ICommandHandler<ClearSaleCouponCommand, SaleDto>
{
    public async Task<Result<SaleDto>> Handle(SetSaleLoyaltyCommand command, CancellationToken cancellationToken)
    {
        var loaded = await access.LoadForUpdateAsync(command.SaleId, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var sale = loaded.Value;
        if (sale.CustomerId == CustomerIds.ConsumidorFinal)
        {
            // The program being off is reported first: there is nothing to assign a customer for.
            var program = await loyalty.GetProgramAsync(cancellationToken);
            return program.Enabled ? SaleErrors.LoyaltyCustomerRequired() : Error.From(ErrorCodes.LoyaltyDisabled, detail: "The loyalty program is not enabled");
        }

        var quote = await loyalty.QuoteRedemptionAsync(sale.CustomerId, command.Points, cancellationToken);
        if (quote.IsFailure)
        {
            return quote.Error;
        }

        var applied = sale.SetLoyaltyDiscount(quote.Value.Points, quote.Value.Amount, clock.UtcNow);
        if (applied.IsFailure)
        {
            return applied.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await view.BuildAsync(sale, cancellationToken);
    }

    public async Task<Result<SaleDto>> Handle(ClearSaleLoyaltyCommand command, CancellationToken cancellationToken) =>
        await ClearAsync(command.SaleId, command.ExpectedVersion, DocDiscountSource.Loyalty, cancellationToken);

    public async Task<Result<SaleDto>> Handle(SetSaleCouponCommand command, CancellationToken cancellationToken)
    {
        var loaded = await access.LoadForUpdateAsync(command.SaleId, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var sale = loaded.Value;
        var code = Coupon.NormalizeCode(command.Code);
        if (code.Length == 0)
        {
            return Error.Validation("code", "is required", "required");
        }

        var coupon = await coupons.FindByCodeAsync(code, cancellationToken);
        if (coupon is null)
        {
            return SaleErrors.CouponInvalid(CouponInvalidReason.NotFound);
        }

        var hasCustomer = sale.CustomerId != CustomerIds.ConsumidorFinal;
        var uses = (await coupons.CountUsesAsync([coupon.Id], cancellationToken)).GetValueOrDefault(coupon.Id);
        var customerUses = hasCustomer && coupon.MaxUsesPerCustomer is not null ? await coupons.CountCustomerUsesAsync(coupon.Id, sale.CustomerId, cancellationToken) : 0;
        if (CouponRules.Check(coupon, clock.UtcNow, sale.PurchaseAmount, hasCustomer, uses, customerUses) is { } reason)
        {
            return SaleErrors.CouponInvalid(reason);
        }

        var applied = sale.SetCouponDiscount(coupon, clock.UtcNow);
        if (applied.IsFailure)
        {
            return applied.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await view.BuildAsync(sale, cancellationToken);
    }

    public async Task<Result<SaleDto>> Handle(ClearSaleCouponCommand command, CancellationToken cancellationToken) =>
        await ClearAsync(command.SaleId, command.ExpectedVersion, DocDiscountSource.Coupon, cancellationToken);

    private async Task<Result<SaleDto>> ClearAsync(Guid saleId, int expectedVersion, DocDiscountSource source, CancellationToken cancellationToken)
    {
        var loaded = await access.LoadForUpdateAsync(saleId, expectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var cleared = loaded.Value.ClearDocumentDiscountOf(source, clock.UtcNow);
        if (cleared.IsFailure)
        {
            return cleared.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await view.BuildAsync(loaded.Value, cancellationToken);
    }
}
