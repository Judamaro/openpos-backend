// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Modules.Organization.Application.Services;
using OpenPos.Modules.Organization.Contracts;
using OpenPos.Modules.Organization.Domain;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.ValueObjects;

namespace OpenPos.Modules.Organization.Tests;

public sealed class ColombianNitTests
{
    [Theory]
    [InlineData("800197268", 4)] // DIAN
    [InlineData("890900608", 9)]
    [InlineData("860034313", 7)]
    [InlineData("899999999", 1)]
    [InlineData("900123456", 8)]
    [InlineData("901234567", 7)]
    [InlineData("1017654321", 9)]
    [InlineData("123456", 3)]
    public void The_check_digit_follows_the_DIAN_algorithm(string body, int expected) =>
        ColombianNit.CheckDigit(body).ShouldBe(expected);

    [Theory]
    [InlineData("800197268-4", "800197268-4")]
    [InlineData("8001972684", "800197268-4")]
    [InlineData("800.197.268-4", "800197268-4")]
    [InlineData("  800 197 268 - 4 ", "800197268-4")]
    [InlineData("900123456-8", "900123456-8")]
    public void Valid_NITs_are_normalized_to_the_hyphen_form(string input, string expected) =>
        ColombianNit.TryNormalize(input).ShouldBe(expected);

    [Theory]
    [InlineData("900123456-7")] // the example of the brief: wrong digit (it is 8)
    [InlineData("800197268-5")]
    [InlineData("8001972685")]
    [InlineData("12345")]
    [InlineData("abc-1")]
    [InlineData("800197268-44")]
    [InlineData("80019726-84-1")]
    [InlineData("")]
    [InlineData(null)]
    public void Invalid_NITs_are_rejected(string? input) => ColombianNit.TryNormalize(input).ShouldBeNull();

    [Fact]
    public void The_validator_answers_INVALID_TAX_ID_and_only_applies_to_Colombia()
    {
        var validator = new ColombiaTaxIdValidator();

        validator.AppliesTo("co").ShouldBeTrue();
        validator.AppliesTo("US").ShouldBeFalse();
        validator.Validate("CO", "900123456-8").Value.ShouldBe("900123456-8");
        validator.Validate("CO", "900123456-7").Error.Code.ShouldBe(ErrorCodes.InvalidTaxId);
    }

    [Fact]
    public void The_validator_with_the_highest_priority_among_those_that_apply_wins()
    {
        ITaxIdValidator[] validators = [new PassThroughTaxIdValidator(), new ColombiaTaxIdValidator(), new FixedValidator(500, "MX", "plugin-" )];

        TaxIdValidation.Validate(validators, "CO", "900123456-7").Error.Code.ShouldBe(ErrorCodes.InvalidTaxId);
        TaxIdValidation.Validate(validators, "US", " 12-3456789 ").Value.ShouldBe("12-3456789");
        TaxIdValidation.Validate(validators, "MX", "abc").Value.ShouldBe("plugin-abc");
        TaxIdValidation.Validate([], "ES", "X").Value.ShouldBe("X");
    }

    private sealed class FixedValidator(int priority, string country, string prefix) : ITaxIdValidator
    {
        public int Priority => priority;

        public bool AppliesTo(string countryCode) => countryCode == country;

        public Result<string> Validate(string countryCode, string taxId) => prefix + taxId;
    }
}

public sealed class BusinessSettingsTests
{
    private static BusinessSettings Create() =>
        BusinessSettings.Create("Tienda SAS", null, "800197268-4", "Calle 1", "Bogota", "co", "cop", "America/Bogota", null, true, RoundingMode.HalfUp, null).Value;

    [Fact]
    public void Creating_normalizes_codes_applies_defaults_and_marks_the_setup_completed()
    {
        var settings = Create();

        settings.CountryCode.ShouldBe("CO");
        settings.BaseCurrency.ShouldBe("COP");
        settings.Locale.ShouldBe("es-CO");
        settings.RequireDiscountReason.ShouldBeTrue();
        settings.SetupCompleted.ShouldBeTrue();
        settings.IsCurrencyLocked.ShouldBeFalse();
        settings.CashRoundingIncrement.ShouldBeNull();
    }

    [Theory]
    [InlineData("", "800197268-4", "CO", "COP", "America/Bogota", "legal_name")]
    [InlineData("x", "", "CO", "COP", "America/Bogota", "tax_id")]
    [InlineData("x", "1", "COL", "COP", "America/Bogota", "country_code")]
    [InlineData("x", "1", "CO", "PESO", "America/Bogota", "base_currency")]
    [InlineData("x", "1", "CO", "COP", "Mars/Olympus", "timezone")]
    public void Invalid_data_is_reported_per_field(string legalName, string taxId, string country, string currency, string timezone, string field)
    {
        var result = BusinessSettings.Create(legalName, null, taxId, null, null, country, currency, timezone, null, true, RoundingMode.HalfUp, null);

        result.IsFailure.ShouldBeTrue();
        result.Error.Errors!.Select(e => e.Field).ShouldContain(field);
    }

    [Fact]
    public void An_update_reports_only_the_fields_that_changed_with_old_and_new_values()
    {
        var settings = Create();

        var changes = settings.Update(new BusinessSettingsPatch(TradeName: "La Tienda", PricesIncludeTax: false, City: "Bogota", CashRoundingIncrement: 50m)).Value;

        changes.Select(c => c.Field).ShouldBe(["trade_name", "prices_include_tax", "cash_rounding_increment"]);
        changes.Single(c => c.Field == "trade_name").Old.ShouldBeNull();
        changes.Single(c => c.Field == "trade_name").New.ShouldBe("La Tienda");
        changes.Single(c => c.Field == "prices_include_tax").Old.ShouldBe(true);
        settings.CashRoundingIncrement.ShouldBe(50m);

        // 0 clears the increment, "" clears an optional text.
        settings.Update(new BusinessSettingsPatch(CashRoundingIncrement: 0m, TradeName: "")).Value.Select(c => c.Field).ShouldBe(["trade_name", "cash_rounding_increment"]);
        settings.CashRoundingIncrement.ShouldBeNull();
        settings.TradeName.ShouldBeNull();
        settings.Update(new BusinessSettingsPatch()).Value.ShouldBeEmpty();
    }

    [Fact]
    public void A_failed_update_changes_nothing()
    {
        var settings = Create();

        var result = settings.Update(new BusinessSettingsPatch(LegalName: "New name", Timezone: "Nowhere/Land"));

        result.Error.Errors!.Single().Field.ShouldBe("timezone");
        settings.LegalName.ShouldBe("Tienda SAS");
    }

    [Fact]
    public void The_base_currency_cannot_change_after_the_first_sale_but_everything_else_can()
    {
        var settings = Create();
        settings.LockCurrency(DateTimeOffset.UtcNow);
        var lockedAt = settings.CurrencyLockedAt;
        settings.LockCurrency(DateTimeOffset.UtcNow.AddDays(1)); // idempotent
        settings.CurrencyLockedAt.ShouldBe(lockedAt);

        var result = settings.Update(new BusinessSettingsPatch(BaseCurrency: "USD"));

        result.Error.Code.ShouldBe(ErrorCodes.CurrencyLocked);
        settings.BaseCurrency.ShouldBe("COP");
        settings.Update(new BusinessSettingsPatch(BaseCurrency: "cop", TradeName: "x")).IsSuccess.ShouldBeTrue();
        settings.Update(new BusinessSettingsPatch(PricesIncludeTax: false)).IsSuccess.ShouldBeTrue(); // allowed any time (CFG-01 RN-3)
    }

    [Fact]
    public void Replacing_the_logo_returns_the_previous_assets()
    {
        var settings = Create();
        var (a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        settings.ChangeLogo(a, b).ShouldBe((null, null));
        settings.ChangeLogo(c, null).ShouldBe((a, b));
        settings.LogoMonoAssetId.ShouldBeNull();
    }
}

public sealed class StructureTests
{
    [Theory]
    [InlineData("A-", 1, "A-00000001")]
    [InlineData("C2-", 42, "C2-00000042")]
    [InlineData("", 123456789, "123456789")]
    [InlineData("T", 99999999, "T99999999")]
    public void Ticket_numbers_are_the_prefix_plus_the_zero_padded_counter(string prefix, long number, string expected) =>
        TicketNumbering.Format(prefix, number).ShouldBe(expected);

    [Fact]
    public void A_new_register_starts_its_counter_at_one()
    {
        var register = Register.Create(Guid.NewGuid(), "caja-1", "Caja 1", " A- ");

        register.NextTicketNumber.ShouldBe(1);
        register.TicketPrefix.ShouldBe("A-");
        register.Code.ShouldBe("CAJA-1");
        register.Status.ShouldBe(RegisterStatus.Active);
    }

    [Fact]
    public void Revoking_a_terminal_is_idempotent_and_a_revoked_terminal_cannot_heartbeat()
    {
        var now = DateTimeOffset.UtcNow;
        var terminal = Terminal.Pair(Guid.NewGuid(), " Tablet ", "", "hash", now);

        terminal.Name.ShouldBe("Tablet");
        terminal.Platform.ShouldBe("unknown");
        terminal.Heartbeat(now.AddMinutes(1), "2.0").IsSuccess.ShouldBeTrue();
        terminal.LastSeenAt.ShouldBe(now.AddMinutes(1));
        terminal.AppVersion.ShouldBe("2.0");

        terminal.Revoke(now.AddMinutes(2)).ShouldBeTrue();
        terminal.Revoke(now.AddMinutes(3)).ShouldBeFalse();
        terminal.RevokedAt.ShouldBe(now.AddMinutes(2));
        terminal.IsActive.ShouldBeFalse();
        terminal.Heartbeat(now.AddMinutes(4), null).Error.Code.ShouldBe(ErrorCodes.Unauthenticated);
    }

    [Fact]
    public void Pairing_codes_live_ten_minutes()
    {
        var now = DateTimeOffset.UtcNow;

        var code = TerminalPairingCode.Issue("hash", Guid.NewGuid(), now, null);

        code.ExpiresAt.ShouldBe(now.AddMinutes(10));
        code.UsedAt.ShouldBeNull();
    }
}
