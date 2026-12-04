// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>The single settings record of the installation (CFG-01 RN-1).</summary>
public sealed partial class BusinessSettings : AggregateRoot<Guid>
{
    /// <summary>Locale used when the wizard does not receive one.</summary>
    public const string DefaultLocale = "es-CO";

    /// <summary>Required by Entity Framework Core.</summary>
    private BusinessSettings()
    {
    }

    /// <summary>Gets the legal name of the business.</summary>
    public string LegalName { get; private set; } = string.Empty;

    /// <summary>Gets the trade name, if any.</summary>
    public string? TradeName { get; private set; }

    /// <summary>Gets the normalized tax id (NIT in Colombia).</summary>
    public string TaxId { get; private set; } = string.Empty;

    /// <summary>Gets the street address, if any.</summary>
    public string? Address { get; private set; }

    /// <summary>Gets the city, if any.</summary>
    public string? City { get; private set; }

    /// <summary>Gets the ISO 3166-1 alpha-2 country code.</summary>
    public string CountryCode { get; private set; } = string.Empty;

    /// <summary>Gets the ISO 4217 base currency; immutable once <see cref="IsCurrencyLocked"/>.</summary>
    public string BaseCurrency { get; private set; } = string.Empty;

    /// <summary>Gets the IANA time zone of the business.</summary>
    public string Timezone { get; private set; } = string.Empty;

    /// <summary>Gets the BCP 47 locale.</summary>
    public string Locale { get; private set; } = DefaultLocale;

    /// <summary>Gets a value indicating whether catalog prices already include tax.</summary>
    public bool PricesIncludeTax { get; private set; } = true;

    /// <summary>Gets the rounding mode applied to money amounts.</summary>
    public RoundingMode RoundingMode { get; private set; } = RoundingMode.HalfUp;

    /// <summary>Gets the increment cash totals are rounded to, if any.</summary>
    public decimal? CashRoundingIncrement { get; private set; }

    /// <summary>Gets the stored logo asset, if any.</summary>
    public Guid? LogoAssetId { get; private set; }

    /// <summary>Gets the stored monochrome logo asset for thermal printers, if any.</summary>
    public Guid? LogoMonoAssetId { get; private set; }

    /// <summary>Gets a value indicating whether the setup wizard created the record.</summary>
    public bool SetupCompleted { get; private set; }

    /// <summary>Set by the first completed sale; from then on <see cref="BaseCurrency"/> is immutable (CFG-01 RN-2).</summary>
    public DateTimeOffset? CurrencyLockedAt { get; private set; }

    /// <summary>Gets a value indicating whether discounts must carry a reason.</summary>
    public bool RequireDiscountReason { get; private set; } = true;

    /// <summary>Gets a value indicating whether the base currency can no longer change.</summary>
    public bool IsCurrencyLocked => CurrencyLockedAt is not null;

    /// <summary>Creates the settings from the setup wizard; the record is born with <see cref="SetupCompleted"/> set.</summary>
    /// <param name="legalName">Legal name.</param>
    /// <param name="tradeName">Trade name.</param>
    /// <param name="taxId">Normalized tax id.</param>
    /// <param name="address">Address.</param>
    /// <param name="city">City.</param>
    /// <param name="countryCode">ISO 3166-1 alpha-2 country code.</param>
    /// <param name="baseCurrency">ISO 4217 base currency.</param>
    /// <param name="timezone">IANA time zone.</param>
    /// <param name="locale">BCP 47 locale; blank uses <see cref="DefaultLocale"/>.</param>
    /// <param name="pricesIncludeTax">Whether prices include tax.</param>
    /// <param name="roundingMode">Rounding mode.</param>
    /// <param name="cashRoundingIncrement">Cash rounding increment; null or 0 for none.</param>
    /// <returns>The settings, or VALIDATION_FAILED listing the malformed fields.</returns>
    public static Result<BusinessSettings> Create(
        string legalName,
        string? tradeName,
        string taxId,
        string? address,
        string? city,
        string countryCode,
        string baseCurrency,
        string timezone,
        string? locale,
        bool pricesIncludeTax,
        RoundingMode roundingMode,
        decimal? cashRoundingIncrement)
    {
        // The record only exists once the wizard created it: setup_completed is true from the first version.
        var settings = new BusinessSettings { Id = Guid.CreateVersion7(), SetupCompleted = true };
        var patch = new BusinessSettingsPatch(
            legalName,
            tradeName,
            taxId,
            address,
            city,
            countryCode,
            baseCurrency,
            timezone,
            string.IsNullOrWhiteSpace(locale) ? DefaultLocale : locale,
            pricesIncludeTax,
            roundingMode,
            cashRoundingIncrement ?? 0m);

        var result = settings.Apply(patch, creating: true);
        return result.IsSuccess ? settings : result.Error;
    }

    /// <summary>
    /// Applies the patch and returns the fields that actually changed. Fails with VALIDATION_FAILED for malformed values and with
    /// CURRENCY_LOCKED when the base currency changes after the first sale. Nothing is modified when it fails.
    /// </summary>
    /// <param name="patch">The fields to change.</param>
    /// <returns>The fields that actually changed, or the validation failure.</returns>
    public Result<IReadOnlyList<FieldChange>> Update(BusinessSettingsPatch patch)
    {
        ArgumentNullException.ThrowIfNull(patch);
        return Apply(patch, creating: false);
    }

    /// <summary>Freezes the base currency from the first completed sale on; later calls keep the first instant.</summary>
    /// <param name="now">Current instant.</param>
    public void LockCurrency(DateTimeOffset now) => CurrencyLockedAt ??= now;

    /// <summary>Replaces the logo assets; returns the previous asset ids so the caller can delete them.</summary>
    /// <param name="logoAssetId">The new logo asset.</param>
    /// <param name="logoMonoAssetId">The new monochrome asset, if any.</param>
    /// <returns>The previous logo and monochrome logo asset ids.</returns>
    public (Guid? Logo, Guid? LogoMono) ChangeLogo(Guid logoAssetId, Guid? logoMonoAssetId)
    {
        var previous = (LogoAssetId, LogoMonoAssetId);
        LogoAssetId = logoAssetId;
        LogoMonoAssetId = logoMonoAssetId;
        return previous;
    }

    private Result<IReadOnlyList<FieldChange>> Apply(BusinessSettingsPatch patch, bool creating)
    {
        var errors = new List<FieldError>();

        var legalName = patch.LegalName is null ? LegalName : patch.LegalName.Trim();
        var tradeName = patch.TradeName is null ? TradeName : NullIfEmpty(patch.TradeName);
        var taxId = patch.TaxId is null ? TaxId : patch.TaxId.Trim();
        var address = patch.Address is null ? Address : NullIfEmpty(patch.Address);
        var city = patch.City is null ? City : NullIfEmpty(patch.City);
        var country = patch.CountryCode is null ? CountryCode : patch.CountryCode.Trim().ToUpperInvariant();
        var currency = patch.BaseCurrency is null ? BaseCurrency : patch.BaseCurrency.Trim().ToUpperInvariant();
        var timezone = patch.Timezone is null ? Timezone : patch.Timezone.Trim();
        var locale = patch.Locale is null ? Locale : patch.Locale.Trim();
        var increment = patch.CashRoundingIncrement is null ? CashRoundingIncrement : (patch.CashRoundingIncrement == 0m ? null : patch.CashRoundingIncrement);

        Require(errors, "legal_name", legalName.Length is > 0 and <= 200, "is required and at most 200 characters");
        Require(errors, "trade_name", tradeName is null || tradeName.Length <= 200, "at most 200 characters");
        Require(errors, "tax_id", taxId.Length is > 0 and <= 30, "is required and at most 30 characters");
        Require(errors, "address", address is null || address.Length <= 300, "at most 300 characters");
        Require(errors, "city", city is null || city.Length <= 100, "at most 100 characters");
        Require(errors, "country_code", CountryRegex().IsMatch(country), "must be an ISO 3166-1 alpha-2 code");
        Require(errors, "base_currency", CurrencyRegex().IsMatch(currency), "must be an ISO 4217 code");
        Require(errors, "timezone", IsKnownTimezone(timezone), "must be an IANA time zone such as America/Bogota");
        Require(errors, "locale", LocaleRegex().IsMatch(locale), "must be a BCP 47 tag such as es-CO");
        Require(errors, "cash_rounding_increment", increment is null || increment > 0, "must be positive");

        if (errors.Count > 0)
        {
            return BusinessSettingsErrors.ValidationFailed(errors);
        }

        if (!creating && IsCurrencyLocked && !string.Equals(currency, BaseCurrency, StringComparison.Ordinal))
        {
            return BusinessSettingsErrors.CurrencyLocked();
        }

        var changes = new List<FieldChange>();
        Set(changes, "legal_name", LegalName, legalName, value => LegalName = value);
        Set(changes, "trade_name", TradeName, tradeName, value => TradeName = value);
        Set(changes, "tax_id", TaxId, taxId, value => TaxId = value);
        Set(changes, "address", Address, address, value => Address = value);
        Set(changes, "city", City, city, value => City = value);
        Set(changes, "country_code", CountryCode, country, value => CountryCode = value);
        Set(changes, "base_currency", BaseCurrency, currency, value => BaseCurrency = value);
        Set(changes, "timezone", Timezone, timezone, value => Timezone = value);
        Set(changes, "locale", Locale, locale, value => Locale = value);
        Set(changes, "prices_include_tax", PricesIncludeTax, patch.PricesIncludeTax ?? PricesIncludeTax, value => PricesIncludeTax = value);
        Set(changes, "rounding_mode", RoundingMode, patch.RoundingMode ?? RoundingMode, value => RoundingMode = value);
        Set(changes, "cash_rounding_increment", CashRoundingIncrement, increment, value => CashRoundingIncrement = value);
        Set(changes, "require_discount_reason", RequireDiscountReason, patch.RequireDiscountReason ?? RequireDiscountReason, value => RequireDiscountReason = value);
        return changes;
    }

    private static void Set<T>(List<FieldChange> changes, string field, T current, T next, Action<T> assign)
    {
        if (EqualityComparer<T>.Default.Equals(current, next))
        {
            return;
        }

        assign(next);
        changes.Add(new FieldChange(field, current, next));
    }

    private static void Require(List<FieldError> errors, string field, bool condition, string message)
    {
        if (!condition)
        {
            errors.Add(new FieldError(field, "invalid", message));
        }
    }

    private static string? NullIfEmpty(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    internal static bool IsKnownTimezone(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        try
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(id);
            return true;
        }
        catch (TimeZoneNotFoundException)
        {
            return false;
        }
        catch (InvalidTimeZoneException)
        {
            return false;
        }
    }

    [GeneratedRegex("^[A-Z]{2}$")]
    private static partial Regex CountryRegex();

    [GeneratedRegex("^[A-Z]{3}$")]
    private static partial Regex CurrencyRegex();

    [GeneratedRegex("^[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8})*$")]
    private static partial Regex LocaleRegex();
}
