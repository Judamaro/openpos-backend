// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.ValueObjects;

namespace OpenPos.Modules.Organization.Contracts;

/// <summary>Read model of <c>business_settings</c> plus the minor units of the base currency, for pricing, cash and receipts.</summary>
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
    Task<BusinessSettingsSnapshot?> GetAsync(CancellationToken cancellationToken = default);
}
