// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Modules.Identity.Domain.Security;
using OpenPos.SharedKernel;

namespace OpenPos.Modules.Identity.Tests;

public sealed class PinPolicyTests
{
    [Theory]
    [InlineData("4827")]
    [InlineData("73915")]
    [InlineData("928461")]
    [InlineData("1357")]
    public void Good_pins_pass(string pin)
    {
        // 1357 is in the blacklist, the others are fine.
        var result = PinPolicy.Validate(pin);
        result.IsSuccess.ShouldBe(pin != "1357");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("123")]
    [InlineData("1234567")]
    [InlineData("12a4")]
    [InlineData("12 34")]
    [InlineData("١٢٣٤")]
    public void Wrong_shapes_are_invalid(string? pin)
    {
        var result = PinPolicy.Validate(pin);

        result.IsFailure.ShouldBeTrue();
        result.Error.Errors!.Single().Code.ShouldBe("invalid_pin");
    }

    [Theory]
    [InlineData("0000")]
    [InlineData("1111")]
    [InlineData("2222")]
    [InlineData("3333")]
    [InlineData("4444")]
    [InlineData("5555")]
    [InlineData("6666")]
    [InlineData("7777")]
    [InlineData("8888")]
    [InlineData("9999")]
    [InlineData("1234")]
    [InlineData("12345")]
    [InlineData("123456")]
    [InlineData("4321")]
    [InlineData("54321")]
    [InlineData("654321")]
    [InlineData("2580")]
    [InlineData("0852")]
    [InlineData("1212")]
    [InlineData("123123")]
    [InlineData("4545")]
    [InlineData("3456")]
    [InlineData("7890")]
    [InlineData("000000")]
    [InlineData("2024")]
    public void Trivial_pins_are_rejected(string pin)
    {
        var result = PinPolicy.Validate(pin);

        result.IsFailure.ShouldBeTrue(pin);
        result.Error.Errors!.Single().Code.ShouldBe("trivial_pin");
    }

    [Theory]
    [InlineData("4827")]
    [InlineData("9153")]
    [InlineData("620481")]
    public void Pins_that_are_not_trivial_are_accepted(string pin) => PinPolicy.IsTrivial(pin).ShouldBeFalse();
}

public sealed class PasswordPolicyTests
{
    private static PasswordPolicyInput Input(string password, string? username = "maria", string[]? business = null, int min = 10, Func<string, bool>? compromised = null) =>
        new(password, username, business ?? ["Tienda de Prueba SAS", "La Tienda"], min, compromised ?? (p => p == "password1234"));

    [Fact]
    public void A_long_passphrase_without_composition_rules_is_accepted() =>
        PasswordPolicy.Validate(Input("correct horse battery staple")).IsSuccess.ShouldBeTrue();

    [Fact]
    public void Shorter_than_the_minimum_is_PASSWORD_TOO_SHORT()
    {
        PasswordPolicy.Validate(Input("short")).Error.Code.ShouldBe(ErrorCodes.PasswordTooShort);
        PasswordPolicy.Validate(Input("exactly-10")).IsSuccess.ShouldBeTrue();
        PasswordPolicy.Validate(Input("nine-char", min: 5)).Error.Code.ShouldBe(ErrorCodes.PasswordTooShort); // the absolute minimum is 10
        PasswordPolicy.Validate(Input("twelve-chars", min: 14)).Error.Code.ShouldBe(ErrorCodes.PasswordTooShort);
    }

    [Fact]
    public void The_length_counts_characters_not_bytes_and_the_maximum_is_128()
    {
        PasswordPolicy.Validate(Input("ñandú-ñandú")).IsSuccess.ShouldBeTrue(); // 11 characters, 15 bytes
        PasswordPolicy.Validate(Input("éééééééééé")).IsSuccess.ShouldBeTrue(); // exactly 10 characters
        PasswordPolicy.Validate(Input(new string('a', 128))).IsSuccess.ShouldBeTrue();
        PasswordPolicy.Validate(Input(new string('a', 129))).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Compromised_passwords_are_rejected_ignoring_nothing_but_what_the_list_decides()
    {
        PasswordPolicy.Validate(Input("password1234")).Error.Code.ShouldBe(ErrorCodes.PasswordCompromised);
        PasswordPolicy.Validate(Input("password12345")).IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData("xx-MARIA-xx-9981")]
    [InlineData("mariá-is-here-2049")]
    [InlineData("la tienda es mia")]
    [InlineData("LaTienda-Segura-1")]
    [InlineData("tienda DE prueba sas!")]
    [InlineData("MI-tienda-de-prueba-SAS")]
    public void Passwords_containing_the_username_or_the_business_name_are_rejected(string password) =>
        PasswordPolicy.Validate(Input(password)).Error.Code.ShouldBe(ErrorCodes.PasswordContainsUsername);

    [Fact]
    public void Very_short_names_are_not_searched_for()
    {
        PasswordPolicy.Validate(Input("a-quite-long-secret-xy", username: "xy", business: ["ab"])).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Without_a_username_or_business_only_length_and_the_list_apply() =>
        PasswordPolicy.Validate(Input("maria-and-the-farm", username: null, business: [])).IsSuccess.ShouldBeTrue();
}

public sealed class LockoutPolicyTests
{
    private static readonly TimeSpan Base = TimeSpan.FromMinutes(15);

    [Theory]
    [InlineData(1, 15)]
    [InlineData(2, 30)]
    [InlineData(3, 60)]
    [InlineData(4, 120)]
    [InlineData(5, 240)]
    [InlineData(6, 480)]
    [InlineData(7, 960)]
    [InlineData(8, 1440)] // 1920 would exceed 24 h
    [InlineData(9, 1440)]
    [InlineData(40, 1440)]
    public void The_lock_doubles_with_every_recurrence_up_to_24_hours(int lockoutCount, int expectedMinutes) =>
        LockoutPolicy.LockDuration(lockoutCount, Base).ShouldBe(TimeSpan.FromMinutes(expectedMinutes));

    [Fact]
    public void No_lock_before_the_first_one() => LockoutPolicy.LockDuration(0, Base).ShouldBe(TimeSpan.Zero);

    [Fact]
    public void The_base_duration_is_configurable() => LockoutPolicy.LockDuration(3, TimeSpan.FromMinutes(1)).ShouldBe(TimeSpan.FromMinutes(4));

    [Fact]
    public void Documented_limits()
    {
        LockoutPolicy.IpFailureThreshold.ShouldBe(20);
        LockoutPolicy.IpWindow.ShouldBe(TimeSpan.FromMinutes(15));
        LockoutPolicy.PinFailureThreshold.ShouldBe(5);
        LockoutPolicy.PinWindow.ShouldBe(TimeSpan.FromMinutes(5));
        LockoutPolicy.PinLockDuration.ShouldBe(TimeSpan.FromMinutes(5));
    }
}
