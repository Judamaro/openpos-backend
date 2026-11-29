// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Tests;

public sealed class PinPolicyTests
{
    [Theory]
    [InlineData("4827")]
    [InlineData("73915")]
    [InlineData("928461")]
    [InlineData("1357")]
    public void Validate_WithGoodPin_Succeeds(string pin)
    {
        // 1357 is in the blacklist, the others are fine.
        var result = PinPolicy.Validate(pin);
        Assert.Equal(pin != "1357", result.IsSuccess);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("123")]
    [InlineData("1234567")]
    [InlineData("12a4")]
    [InlineData("12 34")]
    [InlineData("١٢٣٤")]
    public void Validate_WithWrongShape_ReturnsInvalidPin(string? pin)
    {
        var result = PinPolicy.Validate(pin);

        Assert.True(result.IsFailure);
        Assert.Equal("invalid_pin", result.Error.Errors!.Single().Code);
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
    public void Validate_WithTrivialPin_ReturnsTrivialPin(string pin)
    {
        var result = PinPolicy.Validate(pin);

        Assert.True(result.IsFailure, pin);
        Assert.Equal("trivial_pin", result.Error.Errors!.Single().Code);
    }

    [Theory]
    [InlineData("4827")]
    [InlineData("9153")]
    [InlineData("620481")]
    public void IsTrivial_WithNonTrivialPin_ReturnsFalse(string pin) => Assert.False(PinPolicy.IsTrivial(pin));
}

public sealed class PasswordPolicyTests
{
    private static PasswordPolicyInput Input(string password, string? username = "maria", string[]? business = null, int min = 10, Func<string, bool>? compromised = null) =>
        new(password, username, business ?? ["Tienda de Prueba SAS", "La Tienda"], min, compromised ?? (candidate => candidate == "password1234"));

    [Fact]
    public void Validate_WithLongPassphrase_Succeeds() =>
        Assert.True(PasswordPolicy.Validate(Input("correct horse battery staple")).IsSuccess);

    [Fact]
    public void Validate_ShorterThanMinimum_ReturnsPasswordTooShort()
    {
        Assert.Equal(ErrorCodes.PasswordTooShort, PasswordPolicy.Validate(Input("short")).Error.Code);
        Assert.True(PasswordPolicy.Validate(Input("exactly-10")).IsSuccess);
        Assert.Equal(ErrorCodes.PasswordTooShort, PasswordPolicy.Validate(Input("nine-char", min: 5)).Error.Code); // the absolute minimum is 10
        Assert.Equal(ErrorCodes.PasswordTooShort, PasswordPolicy.Validate(Input("twelve-chars", min: 14)).Error.Code);
    }

    [Fact]
    public void Validate_CountsCharactersNotBytes_AndRejectsMoreThan128()
    {
        Assert.True(PasswordPolicy.Validate(Input("ñandú-ñandú")).IsSuccess); // 11 characters, 15 bytes
        Assert.True(PasswordPolicy.Validate(Input("éééééééééé")).IsSuccess); // exactly 10 characters
        Assert.True(PasswordPolicy.Validate(Input(new string('a', 128))).IsSuccess);
        Assert.True(PasswordPolicy.Validate(Input(new string('a', 129))).IsFailure);
    }

    [Fact]
    public void Validate_WithCompromisedPassword_ReturnsPasswordCompromised()
    {
        Assert.Equal(ErrorCodes.PasswordCompromised, PasswordPolicy.Validate(Input("password1234")).Error.Code);
        Assert.True(PasswordPolicy.Validate(Input("password12345")).IsSuccess);
    }

    [Theory]
    [InlineData("xx-MARIA-xx-9981")]
    [InlineData("mariá-is-here-2049")]
    [InlineData("la tienda es mia")]
    [InlineData("LaTienda-Segura-1")]
    [InlineData("tienda DE prueba sas!")]
    [InlineData("MI-tienda-de-prueba-SAS")]
    public void Validate_ContainingUsernameOrBusinessName_ReturnsPasswordContainsUsername(string password) =>
        Assert.Equal(ErrorCodes.PasswordContainsUsername, PasswordPolicy.Validate(Input(password)).Error.Code);

    [Fact]
    public void Validate_WithVeryShortNames_DoesNotSearchForThem()
    {
        Assert.True(PasswordPolicy.Validate(Input("a-quite-long-secret-xy", username: "xy", business: ["ab"])).IsSuccess);
    }

    [Fact]
    public void Validate_WithoutUsernameOrBusiness_AppliesOnlyLengthAndList() =>
        Assert.True(PasswordPolicy.Validate(Input("maria-and-the-farm", username: null, business: [])).IsSuccess);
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
    public void LockDuration_WithRecurrences_DoublesUpTo24Hours(int lockoutCount, int expectedMinutes) =>
        Assert.Equal(TimeSpan.FromMinutes(expectedMinutes), LockoutPolicy.LockDuration(lockoutCount, Base));

    [Fact]
    public void LockDuration_BeforeFirstLock_ReturnsZero() => Assert.Equal(TimeSpan.Zero, LockoutPolicy.LockDuration(0, Base));

    [Fact]
    public void LockDuration_WithCustomBase_ScalesFromThatBase() => Assert.Equal(TimeSpan.FromMinutes(4), LockoutPolicy.LockDuration(3, TimeSpan.FromMinutes(1)));

    [Fact]
    public void Limits_OfPolicy_MatchTheDocumentedValues()
    {
        Assert.Equal(20, LockoutPolicy.IpFailureThreshold);
        Assert.Equal(TimeSpan.FromMinutes(15), LockoutPolicy.IpWindow);
        Assert.Equal(5, LockoutPolicy.PinFailureThreshold);
        Assert.Equal(TimeSpan.FromMinutes(5), LockoutPolicy.PinWindow);
        Assert.Equal(TimeSpan.FromMinutes(5), LockoutPolicy.PinLockDuration);
    }
}
