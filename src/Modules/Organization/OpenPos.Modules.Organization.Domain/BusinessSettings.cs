// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Events;
using System.Text.RegularExpressions;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.ValueObjects;

namespace OpenPos.Modules.Organization.Domain;

/// <summary>Partial update of the business settings. Null means "unchanged"; an empty string clears an optional text; 0 clears the cash rounding increment.</summary>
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

/// <summary>The single settings record of the installation (CFG-01 RN-1).</summary>
public sealed partial class BusinessSettings : AggregateRoot<Guid>
{
    public const string DefaultLocale = "es-CO";

    private BusinessSettings()
    {
    }

    public string LegalName { get; private set; } = string.Empty;

    public string? TradeName { get; private set; }

    public string TaxId { get; private set; } = string.Empty;

    public string? Address { get; private set; }

    public string? City { get; private set; }

    public string CountryCode { get; private set; } = string.Empty;

    public string BaseCurrency { get; private set; } = string.Empty;

    public string Timezone { get; private set; } = string.Empty;

    public string Locale { get; private set; } = DefaultLocale;

    public bool PricesIncludeTax { get; private set; } = true;

    public RoundingMode RoundingMode { get; private set; } = RoundingMode.HalfUp;

    public decimal? CashRoundingIncrement { get; private set; }

    public Guid? LogoAssetId { get; private set; }

    public Guid? LogoMonoAssetId { get; private set; }

    public bool SetupCompleted { get; private set; }

    /// <summary>Set by the first completed sale; from then on <see cref="BaseCurrency"/> is immutable (CFG-01 RN-2).</summary>
    public DateTimeOffset? CurrencyLockedAt { get; private set; }

    public bool RequireDiscountReason { get; private set; } = true;

    public bool IsCurrencyLocked => CurrencyLockedAt is not null;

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
    public Result<IReadOnlyList<FieldChange>> Update(BusinessSettingsPatch patch)
    {
        ArgumentNullException.ThrowIfNull(patch);
        return Apply(patch, creating: false);
    }

    public void LockCurrency(DateTimeOffset now) => CurrencyLockedAt ??= now;

    /// <summary>Replaces the logo assets; returns the previous asset ids so the caller can delete them.</summary>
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
            return Error.Validation(errors);
        }

        if (!creating && IsCurrencyLocked && !string.Equals(currency, BaseCurrency, StringComparison.Ordinal))
        {
            return Error.From(ErrorCodes.CurrencyLocked, detail: "The base currency cannot change after the first sale");
        }

        var changes = new List<FieldChange>();
        Set(changes, "legal_name", LegalName, legalName, v => LegalName = v);
        Set(changes, "trade_name", TradeName, tradeName, v => TradeName = v);
        Set(changes, "tax_id", TaxId, taxId, v => TaxId = v);
        Set(changes, "address", Address, address, v => Address = v);
        Set(changes, "city", City, city, v => City = v);
        Set(changes, "country_code", CountryCode, country, v => CountryCode = v);
        Set(changes, "base_currency", BaseCurrency, currency, v => BaseCurrency = v);
        Set(changes, "timezone", Timezone, timezone, v => Timezone = v);
        Set(changes, "locale", Locale, locale, v => Locale = v);
        Set(changes, "prices_include_tax", PricesIncludeTax, patch.PricesIncludeTax ?? PricesIncludeTax, v => PricesIncludeTax = v);
        Set(changes, "rounding_mode", RoundingMode, patch.RoundingMode ?? RoundingMode, v => RoundingMode = v);
        Set(changes, "cash_rounding_increment", CashRoundingIncrement, increment, v => CashRoundingIncrement = v);
        Set(changes, "require_discount_reason", RequireDiscountReason, patch.RequireDiscountReason ?? RequireDiscountReason, v => RequireDiscountReason = v);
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

    private static bool IsKnownTimezone(string id)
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
