// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Tests;

public sealed class BusinessSettingsTests
{
    private static BusinessSettings Create() =>
        BusinessSettings.Create("Tienda SAS", null, "800197268-4", "Calle 1", "Bogota", "co", "cop", "America/Bogota", null, true, RoundingMode.HalfUp, null).Value;

    [Fact]
    public void Create_WithLowercaseCodes_NormalizesAppliesDefaultsAndCompletesSetup()
    {
        var settings = Create();

        Assert.Equal("CO", settings.CountryCode);
        Assert.Equal("COP", settings.BaseCurrency);
        Assert.Equal("es-CO", settings.Locale);
        Assert.True(settings.RequireDiscountReason);
        Assert.True(settings.SetupCompleted);
        Assert.False(settings.IsCurrencyLocked);
        Assert.Null(settings.CashRoundingIncrement);
    }

    [Theory]
    [InlineData("", "800197268-4", "CO", "COP", "America/Bogota", "legal_name")]
    [InlineData("x", "", "CO", "COP", "America/Bogota", "tax_id")]
    [InlineData("x", "1", "COL", "COP", "America/Bogota", "country_code")]
    [InlineData("x", "1", "CO", "PESO", "America/Bogota", "base_currency")]
    [InlineData("x", "1", "CO", "COP", "Mars/Olympus", "timezone")]
    public void Create_WithInvalidData_ReportsTheOffendingField(string legalName, string taxId, string country, string currency, string timezone, string field)
    {
        var result = BusinessSettings.Create(legalName, null, taxId, null, null, country, currency, timezone, null, true, RoundingMode.HalfUp, null);

        Assert.True(result.IsFailure);
        Assert.Contains(field, result.Error.Errors!.Select(error => error.Field));
    }

    [Fact]
    public void Update_WithPatch_ReportsOnlyChangedFieldsWithOldAndNewValues()
    {
        var settings = Create();

        var changes = settings.Update(new BusinessSettingsPatch(TradeName: "La Tienda", PricesIncludeTax: false, City: "Bogota", CashRoundingIncrement: 50m)).Value;

        Assert.Equal(new[] { "trade_name", "prices_include_tax", "cash_rounding_increment" }, changes.Select(change => change.Field));
        Assert.Null(changes.Single(change => change.Field == "trade_name").Old);
        Assert.Equal("La Tienda", changes.Single(change => change.Field == "trade_name").New);
        Assert.Equal(true, changes.Single(change => change.Field == "prices_include_tax").Old);
        Assert.Equal(50m, settings.CashRoundingIncrement);

        // 0 clears the increment, "" clears an optional text.
        Assert.Equal(new[] { "trade_name", "cash_rounding_increment" }, settings.Update(new BusinessSettingsPatch(CashRoundingIncrement: 0m, TradeName: "")).Value.Select(change => change.Field));
        Assert.Null(settings.CashRoundingIncrement);
        Assert.Null(settings.TradeName);
        Assert.Empty(settings.Update(new BusinessSettingsPatch()).Value);
    }

    [Fact]
    public void Update_WithInvalidTimezone_ChangesNothing()
    {
        var settings = Create();

        var result = settings.Update(new BusinessSettingsPatch(LegalName: "New name", Timezone: "Nowhere/Land"));

        Assert.Equal("timezone", result.Error.Errors!.Single().Field);
        Assert.Equal("Tienda SAS", settings.LegalName);
    }

    [Fact]
    public void Update_AfterCurrencyLock_RejectsOnlyTheBaseCurrencyChange()
    {
        var settings = Create();
        settings.LockCurrency(DateTimeOffset.UtcNow);
        var lockedAt = settings.CurrencyLockedAt;
        settings.LockCurrency(DateTimeOffset.UtcNow.AddDays(1)); // idempotent
        Assert.Equal(lockedAt, settings.CurrencyLockedAt);

        var result = settings.Update(new BusinessSettingsPatch(BaseCurrency: "USD"));

        Assert.Equal(ErrorCodes.CurrencyLocked, result.Error.Code);
        Assert.Equal("COP", settings.BaseCurrency);
        Assert.True(settings.Update(new BusinessSettingsPatch(BaseCurrency: "cop", TradeName: "x")).IsSuccess);
        Assert.True(settings.Update(new BusinessSettingsPatch(PricesIncludeTax: false)).IsSuccess); // allowed any time (CFG-01 RN-3)
    }

    [Fact]
    public void ChangeLogo_WithNewAssets_ReturnsThePreviousOnes()
    {
        var settings = Create();
        var (logo, monochrome, replacement) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        Assert.Equal((null, null), settings.ChangeLogo(logo, monochrome));
        Assert.Equal((logo, monochrome), settings.ChangeLogo(replacement, null));
        Assert.Null(settings.LogoMonoAssetId);
    }
}
