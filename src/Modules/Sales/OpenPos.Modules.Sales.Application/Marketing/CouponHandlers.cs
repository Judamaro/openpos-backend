// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Marketing;

/// <summary>Handlers of the coupons CRUD (CLI-03 RN-5, <c>marketing.coupons.manage</c>).</summary>
internal sealed class CouponHandlers(ICouponRepository coupons, ISalesUnitOfWork unitOfWork, IAuditLog audit, IEventBus events, IClock clock) :
    IQueryHandler<ListCouponsQuery, IReadOnlyList<CouponDto>>,
    IQueryHandler<GetCouponQuery, CouponDto>,
    ICommandHandler<CreateCouponCommand, CouponDto>,
    ICommandHandler<UpdateCouponCommand, CouponDto>,
    ICommandHandler<DeleteCouponCommand>
{
    public async Task<Result<IReadOnlyList<CouponDto>>> Handle(ListCouponsQuery query, CancellationToken cancellationToken)
    {
        CouponStatus? status = null;
        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            if (!Enum.TryParse<CouponStatus>(query.Status.Trim(), true, out var parsed))
            {
                return Error.Validation("status", "must be ACTIVE or ARCHIVED", "invalid");
            }

            status = parsed;
        }

        var list = await coupons.ListAsync(status, cancellationToken);
        var uses = await coupons.CountUsesAsync(list.Select(coupon => coupon.Id), cancellationToken);
        return Result<IReadOnlyList<CouponDto>>.Success([.. list.Select(coupon => CouponDto.From(coupon, uses.GetValueOrDefault(coupon.Id)))]);
    }

    public async Task<Result<CouponDto>> Handle(GetCouponQuery query, CancellationToken cancellationToken) =>
        await coupons.GetAsync(query.Id, cancellationToken) is { } coupon ? await ToDtoAsync(coupon, cancellationToken) : SaleErrors.CouponNotFound();

    public async Task<Result<CouponDto>> Handle(CreateCouponCommand command, CancellationToken cancellationToken)
    {
        var created = Coupon.Create(
            command.Id,
            new CouponDraft(command.Code, command.Type, command.Value, command.MinPurchase, command.ValidFrom ?? clock.UtcNow, command.ValidTo, command.MaxUses, command.MaxUsesPerCustomer));
        if (created.IsFailure)
        {
            return created.Error;
        }

        var coupon = created.Value;
        if (command.Id is { } requestedId && await coupons.GetAsync(requestedId, cancellationToken) is not null)
        {
            return Error.Validation("id", "is already in use", "id_taken");
        }

        if (await coupons.CodeExistsAsync(coupon.Code, null, cancellationToken))
        {
            return SaleErrors.CouponCodeTaken();
        }

        coupons.Add(coupon);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var dto = CouponDto.From(coupon, 0);
        await audit.RecordAsync(new AuditEntry("coupon.created", "coupon", coupon.Id.ToString(), After: dto), cancellationToken);
        await events.PublishAsync(new CouponCreated(coupon.Id, coupon.Code, dto.Type, coupon.Value), cancellationToken: cancellationToken);
        return dto;
    }

    public async Task<Result<CouponDto>> Handle(UpdateCouponCommand command, CancellationToken cancellationToken)
    {
        var coupon = await coupons.GetAsync(command.Id, cancellationToken);
        if (coupon is null)
        {
            return SaleErrors.CouponNotFound();
        }

        var version = coupon.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        var before = await ToDtoAsync(coupon, cancellationToken);
        var changed = coupon.Update(command.Patch);
        if (changed.IsFailure)
        {
            unitOfWork.DiscardChanges();
            return changed.Error;
        }

        if (command.Patch.Code is not null && await coupons.CodeExistsAsync(coupon.Code, coupon.Id, cancellationToken))
        {
            unitOfWork.DiscardChanges();
            return SaleErrors.CouponCodeTaken();
        }

        if (changed.Value.Count > 0)
        {
            unitOfWork.SetExpectedVersion(coupon, command.ExpectedVersion);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            var after = await ToDtoAsync(coupon, cancellationToken);
            await audit.RecordAsync(new AuditEntry("coupon.updated", "coupon", coupon.Id.ToString(), Before: before.Value, After: after.Value), cancellationToken);
            await events.PublishAsync(new CouponUpdated(coupon.Id, coupon.Code, changed.Value), cancellationToken: cancellationToken);
            return after;
        }

        return before;
    }

    public async Task<Result> Handle(DeleteCouponCommand command, CancellationToken cancellationToken)
    {
        var coupon = await coupons.GetAsync(command.Id, cancellationToken);
        if (coupon is null)
        {
            return SaleErrors.CouponNotFound();
        }

        if (await coupons.HasRedemptionsAsync(coupon.Id, cancellationToken))
        {
            return SaleErrors.CouponInUse();
        }

        var dto = CouponDto.From(coupon, 0);
        coupons.Remove(coupon);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("coupon.deleted", "coupon", coupon.Id.ToString(), Before: dto), cancellationToken);
        return Result.Success();
    }

    private async Task<Result<CouponDto>> ToDtoAsync(Coupon coupon, CancellationToken cancellationToken)
    {
        var uses = await coupons.CountUsesAsync([coupon.Id], cancellationToken);
        return CouponDto.From(coupon, uses.GetValueOrDefault(coupon.Id));
    }
}
