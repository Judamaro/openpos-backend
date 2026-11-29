// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Services;

/// <summary>Dapper implementation of <see cref="IBusinessSettingsReader"/>.</summary>
/// <param name="session">The shared database session.</param>
internal sealed class BusinessSettingsReader(IDbSession session) : IBusinessSettingsReader
{
    /// <inheritdoc />
    public async Task<BusinessSettingsSnapshot?> GetAsync(CancellationToken cancellationToken = default)
    {
        var row = await session.QuerySingleOrDefaultAsync<Row>(
            """
            SELECT b.legal_name, b.trade_name, b.tax_id, b.address, b.city, b.country_code, b.base_currency,
                   c.minor_units, c.symbol, b.timezone, b.locale, b.prices_include_tax, b.rounding_mode,
                   b.cash_rounding_increment, b.require_discount_reason, b.logo_asset_id, b.logo_mono_asset_id,
                   b.currency_locked_at, b.version
              FROM organization.business_settings b
              JOIN organization.currencies c ON c.code = b.base_currency
            """,
            cancellationToken: cancellationToken);
        if (row is null)
        {
            return null;
        }

        return new BusinessSettingsSnapshot(
            row.LegalName,
            row.TradeName,
            row.TaxId,
            row.Address,
            row.City,
            row.CountryCode.Trim(),
            row.BaseCurrency.Trim(),
            row.MinorUnits,
            row.Symbol,
            row.Timezone,
            row.Locale,
            row.PricesIncludeTax,
            row.RoundingMode == "HALF_EVEN" ? RoundingMode.HalfEven : RoundingMode.HalfUp,
            row.CashRoundingIncrement,
            row.RequireDiscountReason,
            row.LogoAssetId,
            row.LogoMonoAssetId,
            row.CurrencyLockedAt is { } locked ? new DateTimeOffset(DateTime.SpecifyKind(locked, DateTimeKind.Utc)) : null,
            row.Version);
    }

    private sealed class Row
    {
        public string LegalName { get; set; } = string.Empty;

        public string? TradeName { get; set; }

        public string TaxId { get; set; } = string.Empty;

        public string? Address { get; set; }

        public string? City { get; set; }

        public string CountryCode { get; set; } = string.Empty;

        public string BaseCurrency { get; set; } = string.Empty;

        public int MinorUnits { get; set; }

        public string Symbol { get; set; } = string.Empty;

        public string Timezone { get; set; } = string.Empty;

        public string Locale { get; set; } = string.Empty;

        public bool PricesIncludeTax { get; set; }

        public string RoundingMode { get; set; } = string.Empty;

        public decimal? CashRoundingIncrement { get; set; }

        public bool RequireDiscountReason { get; set; }

        public Guid? LogoAssetId { get; set; }

        public Guid? LogoMonoAssetId { get; set; }

        public DateTime? CurrencyLockedAt { get; set; }

        public int Version { get; set; }
    }
}
