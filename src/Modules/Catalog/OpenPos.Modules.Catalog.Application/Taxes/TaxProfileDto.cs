// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Taxes;

/// <summary>A tax profile as the API returns it.</summary>
/// <param name="Id">The profile.</param>
/// <param name="Name">The name.</param>
/// <param name="IsDefault">Whether this is the business default.</param>
/// <param name="Status">The status.</param>
/// <param name="Rates">The rates in application order.</param>
/// <param name="Version">The version (ETag).</param>
public sealed record TaxProfileDto(Guid Id, string Name, bool IsDefault, TaxStatus Status, IReadOnlyList<TaxProfileRateDto> Rates, int Version) : IVersioned
{
    /// <summary>Maps a profile.</summary>
    /// <param name="profile">The profile.</param>
    /// <param name="rates">Every rate indexed by id (the rates of the profile are looked up here).</param>
    /// <returns>The DTO.</returns>
    public static TaxProfileDto From(TaxProfile profile, IReadOnlyDictionary<Guid, TaxRate> rates) => new(
        profile.Id,
        profile.Name,
        profile.IsDefault,
        profile.Status,
        [.. profile.Rates.OrderBy(profileRate => profileRate.Sequence).Where(profileRate => rates.ContainsKey(profileRate.RateId)).Select(profileRate =>
        {
            var rate = rates[profileRate.RateId];
            return new TaxProfileRateDto(rate.Id, rate.Name, profileRate.Sequence, rate.Type, rate.Rate, rate.IsCompound, rate.FiscalCode);
        })],
        profile.Version);
}
