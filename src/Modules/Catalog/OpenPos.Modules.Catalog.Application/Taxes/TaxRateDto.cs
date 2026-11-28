// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Taxes;

/// <summary>A tax rate as the API returns it.</summary>
/// <param name="Id">The rate.</param>
/// <param name="Name">The name.</param>
/// <param name="Type">Whether the rate is a percentage or a fixed amount.</param>
/// <param name="Rate">The rate value.</param>
/// <param name="IsCompound">Whether the rate builds on the previous ones.</param>
/// <param name="FiscalCode">The fiscal code, or null.</param>
/// <param name="ValidFrom">The first valid day, or null.</param>
/// <param name="ValidTo">The last valid day, or null.</param>
/// <param name="Status">The status.</param>
/// <param name="Version">The version (ETag).</param>
public sealed record TaxRateDto(
    Guid Id,
    string Name,
    TaxRateType Type,
    [property: RateString] decimal Rate,
    bool IsCompound,
    string? FiscalCode,
    DateOnly? ValidFrom,
    DateOnly? ValidTo,
    TaxStatus Status,
    int Version) : IVersioned
{
    /// <summary>Maps a rate.</summary>
    /// <param name="rate">The rate.</param>
    /// <returns>The DTO.</returns>
    public static TaxRateDto From(TaxRate rate) =>
        new(rate.Id, rate.Name, rate.Type, rate.Rate, rate.IsCompound, rate.FiscalCode, rate.ValidFrom, rate.ValidTo, rate.Status, rate.Version);
}
