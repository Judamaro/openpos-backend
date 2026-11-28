// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Settings;

/// <summary>The business settings as returned by the API.</summary>
/// <param name="LegalName">Legal name of the business.</param>
/// <param name="TradeName">Trade name, if any.</param>
/// <param name="TaxId">Normalized tax id.</param>
/// <param name="Address">Street address, if any.</param>
/// <param name="City">City, if any.</param>
/// <param name="CountryCode">ISO 3166-1 alpha-2 country code.</param>
/// <param name="BaseCurrency">ISO 4217 base currency.</param>
/// <param name="Timezone">IANA time zone.</param>
/// <param name="Locale">BCP 47 locale.</param>
/// <param name="PricesIncludeTax">Whether prices include tax.</param>
/// <param name="RoundingMode">Rounding mode of money amounts.</param>
/// <param name="CashRoundingIncrement">Increment cash totals are rounded to, if any.</param>
/// <param name="RequireDiscountReason">Whether discounts need a reason.</param>
/// <param name="LogoAssetId">Logo asset, if any.</param>
/// <param name="LogoMonoAssetId">Monochrome logo asset, if any.</param>
/// <param name="SetupCompleted">Whether the setup wizard created the record.</param>
/// <param name="CurrencyLocked">Whether the base currency is frozen.</param>
/// <param name="Version">Optimistic-concurrency version.</param>
public sealed record BusinessSettingsDto(
    string LegalName,
    string? TradeName,
    string TaxId,
    string? Address,
    string? City,
    string CountryCode,
    string BaseCurrency,
    string Timezone,
    string Locale,
    bool PricesIncludeTax,
    RoundingMode RoundingMode,
    decimal? CashRoundingIncrement,
    bool RequireDiscountReason,
    Guid? LogoAssetId,
    Guid? LogoMonoAssetId,
    bool SetupCompleted,
    bool CurrencyLocked,
    int Version) : IVersioned
{
    /// <summary>Maps the aggregate to its DTO.</summary>
    /// <param name="settings">The settings aggregate.</param>
    /// <returns>The DTO.</returns>
    public static BusinessSettingsDto From(BusinessSettings settings) => new(
        settings.LegalName,
        settings.TradeName,
        settings.TaxId,
        settings.Address,
        settings.City,
        settings.CountryCode,
        settings.BaseCurrency,
        settings.Timezone,
        settings.Locale,
        settings.PricesIncludeTax,
        settings.RoundingMode,
        settings.CashRoundingIncrement,
        settings.RequireDiscountReason,
        settings.LogoAssetId,
        settings.LogoMonoAssetId,
        settings.SetupCompleted,
        settings.IsCurrencyLocked,
        settings.Version);
}

/// <summary>The result of uploading the business logo.</summary>
/// <param name="LogoAssetId">The stored original.</param>
/// <param name="LogoMonoAssetId">The stored monochrome version, or null for SVG.</param>
/// <param name="ContentType">Content type of the original.</param>
/// <param name="MonochromeWidth">Width of the monochrome version, if any.</param>
/// <param name="Version">New version of the settings.</param>
public sealed record LogoDto(Guid LogoAssetId, Guid? LogoMonoAssetId, string ContentType, int? MonochromeWidth, int Version) : IVersioned;
