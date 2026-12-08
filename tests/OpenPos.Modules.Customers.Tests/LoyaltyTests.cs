// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Tests;

/// <summary>CLI-03: the earn arithmetic, the redemption checks, the settings ranges and the signs of the ledger lines.</summary>
public sealed class LoyaltyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

    private static LoyaltyProgramView Program(bool enabled = true, decimal perPoint = 1000m, decimal value = 10m, int minimum = 0) => new(enabled, perPoint, value, minimum);

    [Theory]
    [InlineData(100000, 1000, 100)]
    [InlineData(99999.9999, 1000, 99)]
    [InlineData(999, 1000, 0)]
    [InlineData(1000, 1000, 1)]
    [InlineData(2500, 1000.5, 2)]
    [InlineData(0, 1000, 0)]
    [InlineData(-500, 1000, 0)]
    public void Earned_IsTheFloorOfTheBasisOverTheAmountPerPoint(double basis, double perPoint, int expected) =>
        Assert.Equal(expected, LoyaltyRules.Earned((decimal)basis, (decimal)perPoint));

    [Fact]
    public void Earned_IsCappedToTheMaximumOfPoints() =>
        Assert.Equal(LoyaltyRules.MaxPoints, LoyaltyRules.Earned(900_000_000_000m, 0.0001m));

    [Theory]
    [InlineData(0, 100, 100)]
    [InlineData(999_999_950, 100, 50)]
    [InlineData(LoyaltyRules.MaxPoints, 10, 0)]
    [InlineData(-LoyaltyRules.MaxPoints, LoyaltyRules.MaxPoints, LoyaltyRules.MaxPoints)]
    [InlineData(LoyaltyRules.MaxPoints, LoyaltyRules.MaxPoints, 0)]
    public void CapEarn_KeepsTheBalanceWithinTheMaximum(int balance, int earned, int expected) => Assert.Equal(expected, LoyaltyRules.CapEarn(balance, earned));

    [Theory]
    [InlineData(0L, true)]
    [InlineData(1_000_000_000L, true)]
    [InlineData(-1_000_000_000L, true)]
    [InlineData(1_000_000_001L, false)]
    [InlineData(-1_000_000_001L, false)]
    [InlineData(long.MaxValue, false)]
    public void IsValidBalance_IsWithinPlusOrMinusTheMaximum(long balance, bool valid) => Assert.Equal(valid, LoyaltyRules.IsValidBalance(balance));

    [Theory]
    [InlineData(5L, 5)]
    [InlineData(3_000_000_000L, LoyaltyRules.MaxPoints)]
    [InlineData(-3_000_000_000L, -LoyaltyRules.MaxPoints)]
    public void ClampBalance_NeverWraps(long balance, int expected) => Assert.Equal(expected, LoyaltyRules.ClampBalance(balance));

    [Fact]
    public void Value_IsPointsTimesTheValueOfAPoint() => Assert.Equal(2550m, LoyaltyRules.Value(255, 10m));

    [Fact]
    public void CheckRedeem_AcceptsAnAmountWithinTheBalanceAndTheMinimum() =>
        Assert.True(LoyaltyRules.CheckRedeem(Program(minimum: 50), 120, 50).IsSuccess);

    [Fact]
    public void CheckRedeem_RejectsMoreThanTheBalanceWithInsufficientPoints()
    {
        var result = LoyaltyRules.CheckRedeem(Program(), 40, 41);

        Assert.Equal(ErrorCodes.InsufficientPoints, result.Error.Code);
        Assert.Equal(40, result.Error.Extensions!["balance"]);
        Assert.Equal(41, result.Error.Extensions["requested"]);
    }

    [Fact]
    public void CheckRedeem_RejectsLessThanTheMinimumEvenWithBalance()
    {
        var result = LoyaltyRules.CheckRedeem(Program(minimum: 100), 500, 99);

        Assert.Equal(ErrorCodes.InsufficientPoints, result.Error.Code);
        Assert.Contains("100", result.Error.Detail);
    }

    [Fact]
    public void CheckRedeem_ANegativeBalanceNeverCoversAnything() =>
        Assert.Equal(ErrorCodes.InsufficientPoints, LoyaltyRules.CheckRedeem(Program(), -5, 1).Error.Code);

    [Fact]
    public void CheckRedeem_WithTheProgramOff_ReturnsLoyaltyDisabled() =>
        Assert.Equal(ErrorCodes.LoyaltyDisabled, LoyaltyRules.CheckRedeem(Program(enabled: false), 500, 10).Error.Code);

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void CheckRedeem_RejectsNonPositivePoints(int points) =>
        Assert.Equal(ErrorCodes.ValidationFailed, LoyaltyRules.CheckRedeem(Program(), 500, points).Error.Code);

    [Fact]
    public void Settings_StartOffWithTheDefaultsAndUpdateOnlyWhatIsSent()
    {
        var settings = LoyaltySettings.Defaults();
        Assert.False(settings.Enabled);
        Assert.Equal(1000m, settings.AmountPerPoint);

        Assert.True(settings.Update(true, null, 25m, 10, Guid.NewGuid(), Now).IsSuccess);

        Assert.True(settings.Enabled);
        Assert.Equal(1000m, settings.AmountPerPoint);
        Assert.Equal(25m, settings.PointValue);
        Assert.Equal(10, settings.MinPointsToRedeem);
    }

    [Theory]
    [InlineData(0, 10, 0)]
    [InlineData(-1, 10, 0)]
    [InlineData(1000.00001, 10, 0)]
    [InlineData(1000, 0, 0)]
    [InlineData(1000, 10, -1)]
    public void Settings_RejectOutOfRangeValuesAndChangeNothing(double perPoint, double value, int minimum)
    {
        var settings = LoyaltySettings.Defaults();

        var result = settings.Update(true, (decimal)perPoint, (decimal)value, minimum, null, Now);

        Assert.True(result.IsFailure);
        Assert.False(settings.Enabled);
        Assert.Equal(1000m, settings.AmountPerPoint);
    }

    [Fact]
    public void LedgerLines_CarryTheSignOfTheirKind()
    {
        var customer = Guid.NewGuid();
        var sale = Guid.NewGuid();

        Assert.Equal(120, CustomerLoyaltyEntry.Earn(customer, sale, 120, 120).Points);
        Assert.Equal(-50, CustomerLoyaltyEntry.Redeem(customer, sale, 50, 70).Points);
        Assert.Equal(-120, CustomerLoyaltyEntry.Reversal(customer, sale, 120, -50).Points);
        Assert.Equal(50, CustomerLoyaltyEntry.Refund(customer, sale, 50, 0).Points);
        Assert.Equal(-7, CustomerLoyaltyEntry.Adjustment(customer, -7, 0, " typo ").Points);
        Assert.Equal("typo", CustomerLoyaltyEntry.Adjustment(customer, -7, 0, " typo ").Note);
    }

    [Fact]
    public async Task AnArchivedCustomer_EarnsNothingAndCannotRedeem_ButTheReversalOfAPastSaleStillWorks()
    {
        var repository = Substitute.For<ILoyaltyRepository>();
        var settings = LoyaltySettings.Defaults();
        settings.Update(true, null, null, null, null, Now);
        repository.GetSettingsAsync(Arg.Any<CancellationToken>()).Returns((settings, true));
        var customerId = Guid.NewGuid();
        var saleId = Guid.NewGuid();
        var archived = new LoyaltyAccount(customerId, false, false, 40, true);
        repository.LockAccountAsync(customerId, Arg.Any<CancellationToken>()).Returns(archived);
        repository.GetAccountAsync(customerId, Arg.Any<CancellationToken>()).Returns(archived);
        var earned = CustomerLoyaltyEntry.Earn(customerId, saleId, 10, 50);
        repository.FindBySaleAsync(saleId, LoyaltyEntryType.Earn, Arg.Any<CancellationToken>()).Returns(earned);
        var ledger = new OpenPos.Modules.Customers.Application.Loyalty.LoyaltyLedgerService(repository, Substitute.For<ICustomersUnitOfWork>(), Substitute.For<OpenPos.Application.Abstractions.Events.IEventBus>());

        var earn = await ledger.EarnAsync(customerId, Guid.NewGuid(), 100000m);
        var redeem = await ledger.RedeemAsync(customerId, Guid.NewGuid(), 10, 100m);
        var reversal = await ledger.ReverseSaleAsync(saleId);

        Assert.Null(earn);
        Assert.True(redeem.IsFailure);
        Assert.True(reversal.IsSuccess);
        repository.Received(1).Add(Arg.Is<CustomerLoyaltyEntry>(entry => entry.Type == LoyaltyEntryType.Reversal));
        repository.DidNotReceive().Add(Arg.Is<CustomerLoyaltyEntry>(entry => entry.Type == LoyaltyEntryType.Earn));
    }
}
