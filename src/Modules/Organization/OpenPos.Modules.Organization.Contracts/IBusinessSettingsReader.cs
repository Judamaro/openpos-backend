// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Contracts;

/// <summary>Read model of <c>business_settings</c> plus the minor units of the base currency, for pricing, cash and receipts.</summary>
/// <param name="LegalName">Legal name of the business.</param>
/// <param name="TradeName">Trade name, if any.</param>
/// <param name="TaxId">Normalized tax id.</param>
/// <param name="Address">Street address, if any.</param>
/// <param name="City">City, if any.</param>
/// <param name="CountryCode">ISO 3166-1 alpha-2 country code.</param>
/// <param name="BaseCurrency">ISO 4217 base currency.</param>
/// <param name="CurrencyMinorUnits">Decimals of the base currency minor unit.</param>
/// <param name="CurrencySymbol">Symbol of the base currency.</param>
/// <param name="Timezone">IANA time zone.</param>
/// <param name="Locale">BCP 47 locale.</param>
/// <param name="PricesIncludeTax">Whether prices include tax.</param>
/// <param name="RoundingMode">Rounding mode of money amounts.</param>
/// <param name="CashRoundingIncrement">Increment cash totals are rounded to, if any.</param>
/// <param name="RequireDiscountReason">Whether discounts need a reason.</param>
/// <param name="LogoAssetId">Logo asset, if any.</param>
/// <param name="LogoMonoAssetId">Monochrome logo asset, if any.</param>
/// <param name="CurrencyLockedAt">Instant the base currency was frozen, if it was.</param>
/// <param name="Version">Optimistic-concurrency version.</param>
public sealed record BusinessSettingsSnapshot(
    string LegalName,
    string? TradeName,
    string TaxId,
    string? Address,
    string? City,
    string CountryCode,
    string BaseCurrency,
    int CurrencyMinorUnits,
    string CurrencySymbol,
    string Timezone,
    string Locale,
    bool PricesIncludeTax,
    RoundingMode RoundingMode,
    decimal? CashRoundingIncrement,
    bool RequireDiscountReason,
    Guid? LogoAssetId,
    Guid? LogoMonoAssetId,
    DateTimeOffset? CurrencyLockedAt,
    int Version);

/// <summary>Public API: business configuration of the installation. Joins the caller's transaction.</summary>
public interface IBusinessSettingsReader
{
    /// <summary>Returns the settings, or null before the setup wizard has run.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The settings snapshot, or null before the wizard ran.</returns>
    Task<BusinessSettingsSnapshot?> GetAsync(CancellationToken cancellationToken = default);
}
