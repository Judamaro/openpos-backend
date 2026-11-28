// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>Partial update of the business settings. Null means "unchanged"; an empty string clears an optional text; 0 clears the cash rounding increment.</summary>
/// <param name="LegalName">New legal name.</param>
/// <param name="TradeName">New trade name.</param>
/// <param name="TaxId">New tax id.</param>
/// <param name="Address">New address.</param>
/// <param name="City">New city.</param>
/// <param name="CountryCode">New ISO 3166-1 alpha-2 country code.</param>
/// <param name="BaseCurrency">New ISO 4217 base currency.</param>
/// <param name="Timezone">New IANA time zone.</param>
/// <param name="Locale">New BCP 47 locale.</param>
/// <param name="PricesIncludeTax">Whether prices include tax.</param>
/// <param name="RoundingMode">New rounding mode.</param>
/// <param name="CashRoundingIncrement">New cash rounding increment; 0 clears it.</param>
/// <param name="RequireDiscountReason">Whether discounts need a reason.</param>
public sealed record BusinessSettingsPatch(
    string? LegalName = null,
    string? TradeName = null,
    string? TaxId = null,
    string? Address = null,
    string? City = null,
    string? CountryCode = null,
    string? BaseCurrency = null,
    string? Timezone = null,
    string? Locale = null,
    bool? PricesIncludeTax = null,
    RoundingMode? RoundingMode = null,
    decimal? CashRoundingIncrement = null,
    bool? RequireDiscountReason = null);
