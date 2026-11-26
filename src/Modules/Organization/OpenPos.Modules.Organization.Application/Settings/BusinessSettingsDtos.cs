// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Modules.Organization.Domain;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.ValueObjects;

namespace OpenPos.Modules.Organization.Application.Settings;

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
    public static BusinessSettingsDto From(BusinessSettings s) => new(
        s.LegalName,
        s.TradeName,
        s.TaxId,
        s.Address,
        s.City,
        s.CountryCode,
        s.BaseCurrency,
        s.Timezone,
        s.Locale,
        s.PricesIncludeTax,
        s.RoundingMode,
        s.CashRoundingIncrement,
        s.RequireDiscountReason,
        s.LogoAssetId,
        s.LogoMonoAssetId,
        s.SetupCompleted,
        s.IsCurrencyLocked,
        s.Version);
}

public sealed record LogoDto(Guid LogoAssetId, Guid? LogoMonoAssetId, string ContentType, int? MonochromeWidth, int Version) : IVersioned;
