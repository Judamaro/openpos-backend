// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Endpoints;

/// <summary>The business settings as the API serializes them.</summary>
/// <param name="LegalName">Legal name.</param>
/// <param name="TradeName">Trade name.</param>
/// <param name="TaxId">Normalized tax id.</param>
/// <param name="Address">Address.</param>
/// <param name="City">City.</param>
/// <param name="CountryCode">ISO 3166-1 alpha-2 country code.</param>
/// <param name="BaseCurrency">ISO 4217 base currency.</param>
/// <param name="Timezone">IANA time zone.</param>
/// <param name="Locale">BCP 47 locale.</param>
/// <param name="PricesIncludeTax">Whether prices include tax.</param>
/// <param name="RoundingMode">Rounding mode.</param>
/// <param name="CashRoundingIncrement">Cash rounding increment.</param>
/// <param name="RequireDiscountReason">Whether discounts need a reason.</param>
/// <param name="LogoAssetId">Logo asset.</param>
/// <param name="LogoMonoAssetId">Monochrome logo asset.</param>
/// <param name="SetupCompleted">Whether the wizard ran.</param>
/// <param name="CurrencyLocked">Whether the base currency is frozen.</param>
/// <param name="Version">Optimistic-concurrency version.</param>
public sealed record BusinessSettingsResponse(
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
    [property: MoneyString] decimal? CashRoundingIncrement,
    bool RequireDiscountReason,
    Guid? LogoAssetId,
    Guid? LogoMonoAssetId,
    bool SetupCompleted,
    bool CurrencyLocked,
    int Version) : IVersioned
{
    /// <summary>Maps the application DTO to the response.</summary>
    /// <param name="dto">The DTO.</param>
    /// <returns>The response.</returns>
    public static BusinessSettingsResponse From(BusinessSettingsDto dto) => new(
        dto.LegalName,
        dto.TradeName,
        dto.TaxId,
        dto.Address,
        dto.City,
        dto.CountryCode,
        dto.BaseCurrency,
        dto.Timezone,
        dto.Locale,
        dto.PricesIncludeTax,
        dto.RoundingMode,
        dto.CashRoundingIncrement,
        dto.RequireDiscountReason,
        dto.LogoAssetId,
        dto.LogoMonoAssetId,
        dto.SetupCompleted,
        dto.CurrencyLocked,
        dto.Version);
}

/// <summary>PATCH body. Absent or null leaves the field unchanged; "" clears an optional text; <c>0</c> clears the cash rounding increment.</summary>
/// <param name="LegalName">New legal name.</param>
/// <param name="TradeName">New trade name.</param>
/// <param name="TaxId">New tax id.</param>
/// <param name="Address">New address.</param>
/// <param name="City">New city.</param>
/// <param name="CountryCode">New country code.</param>
/// <param name="BaseCurrency">New base currency.</param>
/// <param name="Timezone">New time zone.</param>
/// <param name="Locale">New locale.</param>
/// <param name="PricesIncludeTax">Whether prices include tax.</param>
/// <param name="RoundingMode">New rounding mode.</param>
/// <param name="CashRoundingIncrement">New cash rounding increment; 0 clears it.</param>
/// <param name="RequireDiscountReason">Whether discounts need a reason.</param>
public sealed record BusinessSettingsPatchRequest(
    string? LegalName,
    string? TradeName,
    string? TaxId,
    string? Address,
    string? City,
    string? CountryCode,
    string? BaseCurrency,
    string? Timezone,
    string? Locale,
    bool? PricesIncludeTax,
    RoundingMode? RoundingMode,
    [property: MoneyString] decimal? CashRoundingIncrement,
    bool? RequireDiscountReason)
{
    /// <summary>Converts the body to the domain patch.</summary>
    /// <returns>The patch.</returns>
    public BusinessSettingsPatch ToPatch() => new(
        LegalName,
        TradeName,
        TaxId,
        Address,
        City,
        CountryCode,
        BaseCurrency,
        Timezone,
        Locale,
        PricesIncludeTax,
        RoundingMode,
        CashRoundingIncrement,
        RequireDiscountReason);
}
