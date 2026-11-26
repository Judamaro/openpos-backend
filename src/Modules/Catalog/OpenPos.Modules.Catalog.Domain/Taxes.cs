// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Events;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.ValueObjects;

namespace OpenPos.Modules.Catalog.Domain;

public enum TaxStatus
{
    Active,
    Inactive,
}

/// <summary>
/// Validity of a tax rate as business-local calendar dates, both ends inclusive; a null end is open. A rate "valid until 2026-12-31" and
/// another "from 2027-01-01" do not overlap.
/// </summary>
public readonly record struct TaxPeriod(DateOnly? From, DateOnly? To)
{
    public static Result<TaxPeriod> Create(DateOnly? from, DateOnly? to) =>
        from is { } f && to is { } t && t < f
            ? Error.Validation("valid_to", "must not be earlier than valid_from", "period_inverted")
            : new TaxPeriod(from, to);

    public bool Contains(DateOnly date) => (From is null || From <= date) && (To is null || date <= To);

    public bool Overlaps(TaxPeriod other) =>
        (From is null || other.To is null || From <= other.To) && (other.From is null || To is null || other.From <= To);
}

/// <summary>Partial update of a rate. Unset fields stay as they are.</summary>
public sealed record TaxRatePatch(
    string? Name = null,
    TaxRateType? Type = null,
    decimal? Rate = null,
    bool? IsCompound = null,
    Patchable<string?> FiscalCode = default,
    Patchable<DateOnly?> ValidFrom = default,
    Patchable<DateOnly?> ValidTo = default,
    TaxStatus? Status = null);

/// <summary>
/// A tax rate (CFG-05). Rates form a <i>lineage</i> by <c>name + fiscal_code</c> (case-insensitive): the active rates of one lineage must not
/// have overlapping validity periods, which is how a legal change of rate is modelled ("IVA" 19 % until 2026-12-31, "IVA" 20 % from 2027-01-01).
/// </summary>
public sealed class TaxRate : AggregateRoot<Guid>
{
    private TaxRate()
    {
    }

    public string Name { get; private set; } = string.Empty;

    public TaxRateType Type { get; private set; }

    /// <summary>Percent units (19 = 19 %) for <see cref="TaxRateType.Percent"/>, an amount per unit for <see cref="TaxRateType.FixedPerUnit"/>.</summary>
    public decimal Rate { get; private set; }

    public bool IsCompound { get; private set; }

    public string? FiscalCode { get; private set; }

    public DateOnly? ValidFrom { get; private set; }

    public DateOnly? ValidTo { get; private set; }

    public TaxStatus Status { get; private set; } = TaxStatus.Active;

    public TaxPeriod Period => new(ValidFrom, ValidTo);

    public string Lineage => LineageOf(Name, FiscalCode);

    public static string LineageOf(string name, string? fiscalCode) =>
        name.Trim().ToLowerInvariant() + "|" + (fiscalCode?.Trim().ToLowerInvariant() ?? string.Empty);

    public static Result<TaxRate> Create(string name, TaxRateType type, decimal rate, bool isCompound, string? fiscalCode, DateOnly? validFrom, DateOnly? validTo)
    {
        var entity = new TaxRate { Id = Guid.CreateVersion7() };
        var result = entity.Apply(new TaxRatePatch(name, type, rate, isCompound, Patchable<string?>.Of(fiscalCode), Patchable<DateOnly?>.Of(validFrom), Patchable<DateOnly?>.Of(validTo)));
        return result.IsFailure ? result.Error : entity;
    }

    public Result<IReadOnlyList<FieldChange>> Update(TaxRatePatch patch) => Apply(patch);

    /// <summary>True when the rate applies on the business-local <paramref name="date"/>: active and inside its validity period.</summary>
    public bool IsValidOn(DateOnly date) => Status == TaxStatus.Active && Period.Contains(date);

    /// <summary>Fails with RATE_PERIOD_OVERLAP when another active rate of the same lineage covers part of this rate's period.</summary>
    public static Result EnsureNoOverlap(TaxRate candidate, IEnumerable<TaxRate> existing)
    {
        if (candidate.Status != TaxStatus.Active)
        {
            return Result.Success();
        }

        var clash = existing.FirstOrDefault(other =>
            other.Id != candidate.Id && other.Status == TaxStatus.Active && other.Lineage == candidate.Lineage && other.Period.Overlaps(candidate.Period));
        return clash is null
            ? Result.Success()
            : Error.From(ErrorCodes.RatePeriodOverlap, detail: $"'{clash.Name}' already has a rate valid from {Format(clash.ValidFrom)} to {Format(clash.ValidTo)}");
    }

    private static string Format(DateOnly? date) => date?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? "(open)";

    private Result<IReadOnlyList<FieldChange>> Apply(TaxRatePatch patch)
    {
        var name = patch.Name is null ? Name : patch.Name.Trim();
        var type = patch.Type ?? Type;
        var rate = patch.Rate ?? Rate;
        var fiscalCode = patch.FiscalCode.IsSet ? Normalize(patch.FiscalCode.Value) : FiscalCode;
        var from = patch.ValidFrom.IsSet ? patch.ValidFrom.Value : ValidFrom;
        var to = patch.ValidTo.IsSet ? patch.ValidTo.Value : ValidTo;

        if (name.Length is 0 or > 100)
        {
            return Error.Validation("name", "must be 1 to 100 characters");
        }

        if (fiscalCode is { Length: > 10 })
        {
            return Error.Validation("fiscal_code", "must be at most 10 characters");
        }

        if (rate < 0 || (type == TaxRateType.Percent && rate > 100) || rate > 999_999m || decimal.Round(rate, 6) != rate)
        {
            return Error.Validation("rate", type == TaxRateType.Percent ? "must be between 0 and 100 with at most 6 decimals" : "must be a non-negative amount with at most 6 decimals");
        }

        var period = TaxPeriod.Create(from, to);
        if (period.IsFailure)
        {
            return period.Error;
        }

        var changes = new List<FieldChange>();
        Track(changes, "name", Name, name, v => Name = v);
        Track(changes, "type", Type, type, v => Type = v);
        Track(changes, "rate", Rate, rate, v => Rate = v);
        Track(changes, "is_compound", IsCompound, patch.IsCompound ?? IsCompound, v => IsCompound = v);
        Track(changes, "fiscal_code", FiscalCode, fiscalCode, v => FiscalCode = v);
        Track(changes, "valid_from", ValidFrom, from, v => ValidFrom = v);
        Track(changes, "valid_to", ValidTo, to, v => ValidTo = v);
        Track(changes, "status", Status, patch.Status ?? Status, v => Status = v);
        return changes;
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static void Track<T>(List<FieldChange> changes, string field, T current, T next, Action<T> assign)
    {
        if (EqualityComparer<T>.Default.Equals(current, next))
        {
            return;
        }

        assign(next);
        changes.Add(new FieldChange(field, current, next));
    }
}

/// <summary>A rate inside a profile, applied in <see cref="Sequence"/> order (compound rates build on the previous ones).</summary>
public sealed class TaxProfileRate
{
    private TaxProfileRate()
    {
    }

    public TaxProfileRate(Guid profileId, Guid rateId, int sequence)
    {
        ProfileId = profileId;
        RateId = rateId;
        Sequence = sequence;
    }

    public Guid ProfileId { get; private set; }

    public Guid RateId { get; private set; }

    public int Sequence { get; internal set; }
}

/// <summary>A named group of rates assigned to categories and products (CFG-05). Exactly one profile is the business default.</summary>
public sealed class TaxProfile : AggregateRoot<Guid>
{
    private readonly List<TaxProfileRate> _rates = [];

    private TaxProfile()
    {
    }

    public string Name { get; private set; } = string.Empty;

    public bool IsDefault { get; private set; }

    public TaxStatus Status { get; private set; } = TaxStatus.Active;

    public IReadOnlyList<TaxProfileRate> Rates => _rates;

    public IReadOnlyList<Guid> RateIds => _rates.OrderBy(r => r.Sequence).Select(r => r.RateId).ToList();

    public static Result<TaxProfile> Create(string name, IReadOnlyList<Guid> rateIds, bool isDefault)
    {
        var profile = new TaxProfile { Id = Guid.CreateVersion7(), IsDefault = isDefault };
        var named = profile.Rename(name);
        if (named.IsFailure)
        {
            return named.Error;
        }

        var rates = profile.SetRates(rateIds);
        return rates.IsFailure ? rates.Error : profile;
    }

    public Result Rename(string name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > 100)
        {
            return Error.Validation("name", "must be 1 to 100 characters");
        }

        Name = trimmed;
        return Result.Success();
    }

    /// <summary>Replaces the rates; the list order is the application order. A rate may appear once.</summary>
    public Result SetRates(IReadOnlyList<Guid> rateIds)
    {
        if (rateIds.Distinct().Count() != rateIds.Count)
        {
            return Error.Validation("rate_ids", "a rate can appear only once in a profile", "duplicate_rate");
        }

        var keep = rateIds.ToHashSet();
        _rates.RemoveAll(r => !keep.Contains(r.RateId));
        for (var i = 0; i < rateIds.Count; i++)
        {
            var existing = _rates.FirstOrDefault(r => r.RateId == rateIds[i]);
            if (existing is null)
            {
                _rates.Add(new TaxProfileRate(Id, rateIds[i], i + 1));
            }
            else
            {
                existing.Sequence = i + 1;
            }
        }

        return Result.Success();
    }

    public void MakeDefault() => IsDefault = true;

    /// <summary>The default profile can only be replaced by designating another one, never simply unset or deactivated.</summary>
    public Result ClearDefault()
    {
        if (IsDefault)
        {
            return Error.From(ErrorCodes.DefaultProfileRequired, detail: "Designate another default profile first");
        }

        return Result.Success();
    }

    /// <summary>Called by the repository once another profile has taken over the default flag.</summary>
    public void LoseDefault() => IsDefault = false;

    public Result Deactivate()
    {
        if (IsDefault)
        {
            return Error.From(ErrorCodes.DefaultProfileRequired, detail: "The default profile cannot be deactivated; designate another default first");
        }

        Status = TaxStatus.Inactive;
        return Result.Success();
    }

    public void Activate() => Status = TaxStatus.Active;
}

/// <summary>A category as seen by the tax resolution: its own profile and its parent.</summary>
public sealed record TaxCategoryNode(Guid Id, Guid? ParentId, Guid? TaxProfileId);

/// <summary>Resolution order of CFG-05 RN-3: product, category, ancestor categories, business default. The first non-null wins.</summary>
public static class TaxProfileResolution
{
    public static (Guid ProfileId, TaxSource Source)? Resolve(
        Guid? productProfileId,
        Guid? categoryId,
        IReadOnlyDictionary<Guid, TaxCategoryNode> categories,
        Guid? defaultProfileId)
    {
        if (productProfileId is { } own)
        {
            return (own, TaxSource.Product);
        }

        var visited = new HashSet<Guid>();
        var current = categoryId;
        var first = true;
        while (current is { } id && visited.Add(id) && categories.TryGetValue(id, out var node))
        {
            if (node.TaxProfileId is { } profile)
            {
                return (profile, first ? TaxSource.Category : TaxSource.ParentCategory);
            }

            first = false;
            current = node.ParentId;
        }

        return defaultProfileId is { } fallback ? (fallback, TaxSource.Default) : null;
    }
}

/// <summary>Converts an instant to the business-local calendar date used to evaluate rate validity.</summary>
public static class BusinessCalendar
{
    public static DateOnly LocalDate(DateTimeOffset instantUtc, string timezoneId)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(timezoneId);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instantUtc, zone).DateTime);
    }
}
