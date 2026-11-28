// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>A named group of rates assigned to categories and products (CFG-05). Exactly one profile is the business default.</summary>
public sealed class TaxProfile : AggregateRoot<Guid>
{
    private readonly List<TaxProfileRate> _rates = [];

    /// <summary>Required by Entity Framework Core.</summary>
    private TaxProfile()
    {
    }

    /// <summary>Gets the name, 1 to 100 characters.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether this is the business default profile.</summary>
    public bool IsDefault { get; private set; }

    /// <summary>Gets the status.</summary>
    public TaxStatus Status { get; private set; } = TaxStatus.Active;

    /// <summary>Gets the rates of the profile with their sequence.</summary>
    public IReadOnlyList<TaxProfileRate> Rates => _rates;

    /// <summary>Gets the ids of the rates in application order.</summary>
    public IReadOnlyList<Guid> RateIds => _rates.OrderBy(rate => rate.Sequence).Select(rate => rate.RateId).ToList();

    /// <summary>Creates a profile, validating its name and rates.</summary>
    /// <param name="name">The name.</param>
    /// <param name="rateIds">The rates in application order.</param>
    /// <param name="isDefault">Whether the profile is the business default.</param>
    /// <returns>The profile, or the validation error.</returns>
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

    /// <summary>Renames the profile.</summary>
    /// <param name="name">The new name.</param>
    /// <returns>Success, or the validation error.</returns>
    public Result Rename(string name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > 100)
        {
            return TaxProfileErrors.InvalidName();
        }

        Name = trimmed;
        return Result.Success();
    }

    /// <summary>Replaces the rates; the list order is the application order. A rate may appear once.</summary>
    /// <param name="rateIds">The rates in application order.</param>
    /// <returns>Success, or the duplicate-rate error.</returns>
    public Result SetRates(IReadOnlyList<Guid> rateIds)
    {
        if (rateIds.Distinct().Count() != rateIds.Count)
        {
            return TaxProfileErrors.DuplicateRate();
        }

        var keep = rateIds.ToHashSet();
        _rates.RemoveAll(rate => !keep.Contains(rate.RateId));
        for (var index = 0; index < rateIds.Count; index++)
        {
            var existing = _rates.FirstOrDefault(rate => rate.RateId == rateIds[index]);
            if (existing is null)
            {
                _rates.Add(new TaxProfileRate(Id, rateIds[index], index + 1));
            }
            else
            {
                existing.Sequence = index + 1;
            }
        }

        return Result.Success();
    }

    /// <summary>Flags the profile as the business default.</summary>
    public void MakeDefault() => IsDefault = true;

    /// <summary>The default profile can only be replaced by designating another one, never simply unset or deactivated.</summary>
    /// <returns>Success when the profile is not the default; DEFAULT_PROFILE_REQUIRED otherwise.</returns>
    public Result ClearDefault()
    {
        if (IsDefault)
        {
            return TaxProfileErrors.DefaultRequired();
        }

        return Result.Success();
    }

    /// <summary>Called by the repository once another profile has taken over the default flag.</summary>
    public void LoseDefault() => IsDefault = false;

    /// <summary>Deactivates the profile; the default profile cannot be deactivated.</summary>
    /// <returns>Success, or DEFAULT_PROFILE_REQUIRED when the profile is the default.</returns>
    public Result Deactivate()
    {
        if (IsDefault)
        {
            return TaxProfileErrors.DefaultCannotBeDeactivated();
        }

        Status = TaxStatus.Inactive;
        return Result.Success();
    }

    /// <summary>Activates the profile.</summary>
    public void Activate() => Status = TaxStatus.Active;
}
