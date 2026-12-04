// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain.Coupons;

/// <summary>A discount code for the document of a sale (CLI-03 RN-5). The uses live in <see cref="CouponRedemption"/>; they are counted under the row lock of the coupon.</summary>
public sealed class Coupon : AggregateRoot<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private Coupon()
    {
    }

    /// <summary>Gets the code: upper case, 4 to 30 characters of <c>A-Z</c>, <c>0-9</c> and <c>-</c>, unique.</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>Gets how <see cref="Value"/> is read.</summary>
    public CouponType Type { get; private set; }

    /// <summary>Gets the percentage (0 to 100) or the amount.</summary>
    public decimal Value { get; private set; }

    /// <summary>Gets the minimum purchase the coupon needs, if any.</summary>
    public decimal? MinPurchase { get; private set; }

    /// <summary>Gets when the coupon starts to be valid.</summary>
    public DateTimeOffset ValidFrom { get; private set; }

    /// <summary>Gets when the coupon expires, if it does.</summary>
    public DateTimeOffset? ValidTo { get; private set; }

    /// <summary>Gets how many times the coupon can be used in total, if limited.</summary>
    public int? MaxUses { get; private set; }

    /// <summary>Gets how many times one customer can use it, if limited (it then needs an identified customer).</summary>
    public int? MaxUsesPerCustomer { get; private set; }

    /// <summary>Gets the status.</summary>
    public CouponStatus Status { get; private set; } = CouponStatus.Active;

    /// <summary>Creates a coupon.</summary>
    /// <param name="id">The client-chosen id, or <c>null</c>.</param>
    /// <param name="draft">The fields.</param>
    /// <returns>The coupon, or a validation error.</returns>
    public static Result<Coupon> Create(Guid? id, CouponDraft draft)
    {
        var coupon = new Coupon { Id = id ?? Guid.CreateVersion7() };
        var applied = coupon.Apply(draft);
        return applied.IsFailure ? applied.Error : coupon;
    }

    /// <summary>Applies a partial update.</summary>
    /// <param name="patch">What changes.</param>
    /// <returns>The wire names of the fields that changed, or a validation error (nothing changes then).</returns>
    public Result<IReadOnlyList<string>> Update(CouponPatch patch)
    {
        var before = Snapshot();
        var draft = new CouponDraft(
            patch.Code ?? Code,
            patch.Type ?? Type,
            patch.Value ?? Value,
            patch.MinPurchase.IsSet ? patch.MinPurchase.Value : MinPurchase,
            patch.ValidFrom ?? ValidFrom,
            patch.ValidTo.IsSet ? patch.ValidTo.Value : ValidTo,
            patch.MaxUses.IsSet ? patch.MaxUses.Value : MaxUses,
            patch.MaxUsesPerCustomer.IsSet ? patch.MaxUsesPerCustomer.Value : MaxUsesPerCustomer,
            patch.Status ?? Status);
        var applied = Apply(draft);
        if (applied.IsFailure)
        {
            return applied.Error;
        }

        var after = Snapshot();
        return Result<IReadOnlyList<string>>.Success([.. before.Keys.Where(key => !Equals(before[key], after[key]))]);
    }

    /// <summary>Normalizes a code: trimmed and upper case.</summary>
    /// <param name="code">The code as typed.</param>
    /// <returns>The normalized code.</returns>
    public static string NormalizeCode(string? code) => (code ?? string.Empty).Trim().ToUpperInvariant();

    private Result Apply(CouponDraft draft)
    {
        var code = NormalizeCode(draft.Code);
        if (!CouponRules.IsValidCode(code))
        {
            return Error.Validation("code", "must have 4 to 30 characters: A-Z, 0-9 and -", "invalid");
        }

        if (!CouponRules.IsValidValue(draft.Type, draft.Value))
        {
            return Error.Validation(
                "value",
                draft.Type == CouponType.Percent ? "must be greater than 0 and at most 100, with at most 2 decimals" : "must be greater than zero, with at most 4 decimals",
                "invalid");
        }

        if (draft.MinPurchase is { } minPurchase && (minPurchase < 0m || decimal.Round(minPurchase, 4) != minPurchase || minPurchase > CouponRules.MaxAmount))
        {
            return Error.Validation("min_purchase", "must be zero or positive, with at most 4 decimals", "invalid");
        }

        if (draft.ValidTo is { } validTo && validTo <= draft.ValidFrom)
        {
            return Error.Validation("valid_to", "must be after valid_from", "invalid");
        }

        if (draft.MaxUses is < 1)
        {
            return Error.Validation("max_uses", "must be at least 1", "invalid");
        }

        if (draft.MaxUsesPerCustomer is < 1)
        {
            return Error.Validation("max_uses_per_customer", "must be at least 1", "invalid");
        }

        Code = code;
        Type = draft.Type;
        Value = draft.Value;
        MinPurchase = draft.MinPurchase;
        ValidFrom = draft.ValidFrom;
        ValidTo = draft.ValidTo;
        MaxUses = draft.MaxUses;
        MaxUsesPerCustomer = draft.MaxUsesPerCustomer;
        Status = draft.Status;
        return Result.Success();
    }

    private Dictionary<string, object?> Snapshot() =>
        new()
        {
            ["code"] = Code,
            ["type"] = Type,
            ["value"] = Value,
            ["min_purchase"] = MinPurchase,
            ["valid_from"] = ValidFrom,
            ["valid_to"] = ValidTo,
            ["max_uses"] = MaxUses,
            ["max_uses_per_customer"] = MaxUsesPerCustomer,
            ["status"] = Status,
        };
}

/// <summary>The fields of a coupon.</summary>
/// <param name="Code">The code.</param>
/// <param name="Type">PERCENT or AMOUNT.</param>
/// <param name="Value">The percentage or the amount.</param>
/// <param name="MinPurchase">The minimum purchase.</param>
/// <param name="ValidFrom">When it starts.</param>
/// <param name="ValidTo">When it expires.</param>
/// <param name="MaxUses">The total uses.</param>
/// <param name="MaxUsesPerCustomer">The uses per customer.</param>
/// <param name="Status">The status.</param>
public sealed record CouponDraft(
    string? Code,
    CouponType Type,
    decimal Value,
    decimal? MinPurchase,
    DateTimeOffset ValidFrom,
    DateTimeOffset? ValidTo,
    int? MaxUses,
    int? MaxUsesPerCustomer,
    CouponStatus Status = CouponStatus.Active);

/// <summary>A partial update of a coupon: <c>null</c> keeps the value; the nullable fields are <see cref="Patchable{T}"/> so they can be cleared.</summary>
/// <param name="Code">The new code.</param>
/// <param name="Type">The new type.</param>
/// <param name="Value">The new value.</param>
/// <param name="MinPurchase">The new minimum purchase (null clears it).</param>
/// <param name="ValidFrom">The new start.</param>
/// <param name="ValidTo">The new expiry (null clears it).</param>
/// <param name="MaxUses">The new total uses (null clears the limit).</param>
/// <param name="MaxUsesPerCustomer">The new uses per customer (null clears the limit).</param>
/// <param name="Status">The new status.</param>
public sealed record CouponPatch(
    string? Code = null,
    CouponType? Type = null,
    decimal? Value = null,
    Patchable<decimal?> MinPurchase = default,
    DateTimeOffset? ValidFrom = null,
    Patchable<DateTimeOffset?> ValidTo = default,
    Patchable<int?> MaxUses = default,
    Patchable<int?> MaxUsesPerCustomer = default,
    CouponStatus? Status = null);
