// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>
/// A tax rate (CFG-05). Rates form a <i>lineage</i> by <c>name + fiscal_code</c> (case-insensitive): the active rates of one lineage must not
/// have overlapping validity periods, which is how a legal change of rate is modelled ("IVA" 19 % until 2026-12-31, "IVA" 20 % from 2027-01-01).
/// </summary>
public sealed class TaxRate : AggregateRoot<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private TaxRate()
    {
    }

    /// <summary>Gets the name, 1 to 100 characters.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets whether the rate is a percentage or a fixed amount per unit.</summary>
    public TaxRateType Type { get; private set; }

    /// <summary>Gets the rate: percent units (19 = 19 %) for <see cref="TaxRateType.Percent"/>, an amount per unit for <see cref="TaxRateType.FixedPerUnit"/>.</summary>
    public decimal Rate { get; private set; }

    /// <summary>Gets a value indicating whether the rate builds on the previous rates of its profile.</summary>
    public bool IsCompound { get; private set; }

    /// <summary>Gets the fiscal code, at most 10 characters.</summary>
    public string? FiscalCode { get; private set; }

    /// <summary>Gets the first valid day, or null when open.</summary>
    public DateOnly? ValidFrom { get; private set; }

    /// <summary>Gets the last valid day, or null when open.</summary>
    public DateOnly? ValidTo { get; private set; }

    /// <summary>Gets the status.</summary>
    public TaxStatus Status { get; private set; } = TaxStatus.Active;

    /// <summary>Gets the validity period.</summary>
    public TaxPeriod Period => new(ValidFrom, ValidTo);

    /// <summary>Gets the lineage key (name plus fiscal code, case-insensitive).</summary>
    public string Lineage => LineageOf(Name, FiscalCode);

    /// <summary>Builds the lineage key of a name and a fiscal code.</summary>
    /// <param name="name">The rate name.</param>
    /// <param name="fiscalCode">The fiscal code, if any.</param>
    /// <returns>The lineage key.</returns>
    public static string LineageOf(string name, string? fiscalCode) =>
        name.Trim().ToLowerInvariant() + "|" + (fiscalCode?.Trim().ToLowerInvariant() ?? string.Empty);

    /// <summary>Creates a rate, validating every field.</summary>
    /// <param name="name">The name.</param>
    /// <param name="type">Whether the rate is a percentage or a fixed amount.</param>
    /// <param name="rate">The rate.</param>
    /// <param name="isCompound">Whether the rate is compound.</param>
    /// <param name="fiscalCode">The fiscal code, if any.</param>
    /// <param name="validFrom">The first valid day, or null when open.</param>
    /// <param name="validTo">The last valid day, or null when open.</param>
    /// <returns>The rate, or the validation error.</returns>
    public static Result<TaxRate> Create(string name, TaxRateType type, decimal rate, bool isCompound, string? fiscalCode, DateOnly? validFrom, DateOnly? validTo)
    {
        var entity = new TaxRate { Id = Guid.CreateVersion7() };
        var result = entity.Apply(new TaxRatePatch(name, type, rate, isCompound, Patchable<string?>.Of(fiscalCode), Patchable<DateOnly?>.Of(validFrom), Patchable<DateOnly?>.Of(validTo)));
        return result.IsFailure ? result.Error : entity;
    }

    /// <summary>Fails with RATE_PERIOD_OVERLAP when another active rate of the same lineage covers part of this rate's period.</summary>
    /// <param name="candidate">The rate being saved.</param>
    /// <param name="existing">The rates already stored.</param>
    /// <returns>Success, or the overlap error.</returns>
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
            : TaxRateErrors.PeriodOverlap(clash.Name, Format(clash.ValidFrom), Format(clash.ValidTo));
    }

    /// <summary>Applies the patch.</summary>
    /// <param name="patch">The fields to change.</param>
    /// <returns>The changes made, or the validation error.</returns>
    public Result<IReadOnlyList<FieldChange>> Update(TaxRatePatch patch) => Apply(patch);

    /// <summary>True when the rate applies on the business-local <paramref name="date"/>: active and inside its validity period.</summary>
    /// <param name="date">The business-local date.</param>
    /// <returns>True when the rate applies on the date.</returns>
    public bool IsValidOn(DateOnly date) => Status == TaxStatus.Active && Period.Contains(date);

    private static string Format(DateOnly? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "(open)";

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
            return TaxRateErrors.InvalidName();
        }

        if (fiscalCode is { Length: > 10 })
        {
            return TaxRateErrors.FiscalCodeTooLong();
        }

        if (rate < 0 || (type == TaxRateType.Percent && rate > 100) || rate > 999_999m || decimal.Round(rate, 6) != rate)
        {
            return TaxRateErrors.InvalidRate(type);
        }

        var period = TaxPeriod.Create(from, to);
        if (period.IsFailure)
        {
            return period.Error;
        }

        var changes = new List<FieldChange>();
        Track(changes, "name", Name, name, value => Name = value);
        Track(changes, "type", Type, type, value => Type = value);
        Track(changes, "rate", Rate, rate, value => Rate = value);
        Track(changes, "is_compound", IsCompound, patch.IsCompound ?? IsCompound, value => IsCompound = value);
        Track(changes, "fiscal_code", FiscalCode, fiscalCode, value => FiscalCode = value);
        Track(changes, "valid_from", ValidFrom, from, value => ValidFrom = value);
        Track(changes, "valid_to", ValidTo, to, value => ValidTo = value);
        Track(changes, "status", Status, patch.Status ?? Status, value => Status = value);
        return changes;
    }
}
