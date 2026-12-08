// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Tests;

/// <summary>CLI-04: the balance arithmetic, the limit and payment checks and the credit settings of the customer aggregate.</summary>
public sealed class CustomerCreditTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

    private static CreditAccount Account(decimal balance, decimal limit = 500000m, bool enabled = true, bool system = false, bool anonymized = false, bool archived = false) =>
        new(Guid.CreateVersion7(), system, anonymized, enabled, limit, balance, archived);

    private static Customer NewCustomer() =>
        Customer.Create(null, Now, CustomerType.Person, "Ana Pérez", null, null, null, null, null, null, null, false, null, null, null).Value;

    [Fact]
    public void Balance_AddsChargesAndAdjustmentsAndSubtractsPaymentsAndReversals()
    {
        var balance = CreditRules.Balance(
        [
            (CreditEntryType.Charge, 300000m),
            (CreditEntryType.Charge, 150000m),
            (CreditEntryType.Payment, 200000m),
            (CreditEntryType.Reversal, 50000m),
            (CreditEntryType.Adjustment, 10000m),
            (CreditEntryType.Adjustment, -5000m),
        ]);

        Assert.Equal(205000m, balance);
    }

    [Fact]
    public void Balance_OfAnEmptyLedger_IsZero() => Assert.Equal(0m, CreditRules.Balance([]));

    [Theory]
    [InlineData(true, 500000, 300000, 200000)]
    [InlineData(true, 500000, 500000, 0)]
    [InlineData(true, 500000, 600000, 0)]
    [InlineData(true, 500000, -20000, 520000)]
    [InlineData(false, 500000, 0, 0)]
    public void Available_IsTheLimitMinusTheBalanceNeverNegativeAndZeroWhenDisabled(bool enabled, decimal limit, decimal balance, decimal expected) =>
        Assert.Equal(expected, CreditRules.Available(enabled, limit, balance));

    [Fact]
    public void CheckCharge_WithinTheLimit_Succeeds() => Assert.True(CreditRules.CheckCharge(Account(300000m), 150000m).IsSuccess);

    [Fact]
    public void CheckCharge_ExactlyAtTheLimit_Succeeds() => Assert.True(CreditRules.CheckCharge(Account(450000m), 50000m).IsSuccess);

    [Fact]
    public void CheckCharge_AboveTheLimit_FailsWithTheAvailableAmount()
    {
        var result = CreditRules.CheckCharge(Account(450000m), 100000m);

        Assert.Equal(ErrorCodes.CreditLimitExceeded, result.Error.Code);
        Assert.Equal("50000.0000", result.Error.Extensions!["available"]);
    }

    [Fact]
    public void CheckCharge_WhenCreditIsNotEnabled_FailsWithCreditNotAllowed() =>
        Assert.Equal(ErrorCodes.CreditNotAllowed, CreditRules.CheckCharge(Account(0m, enabled: false), 1000m).Error.Code);

    [Fact]
    public void CheckCharge_ForTheSystemCustomer_FailsWithCustomerRequired() =>
        Assert.Equal(ErrorCodes.CustomerRequired, CreditRules.CheckCharge(Account(0m, system: true), 1000m).Error.Code);

    [Fact]
    public void CheckCharge_PaymentAndAdjustment_ForAnArchivedCustomer_FailWithCreditNotAllowed()
    {
        var archived = Account(0m, archived: true);

        Assert.Equal(ErrorCodes.CreditNotAllowed, CreditRules.CheckCharge(archived, 1000m).Error.Code);
        Assert.Equal(ErrorCodes.CreditNotAllowed, CreditRules.CheckPayment(archived, 1000m).Error.Code);
        Assert.Equal(ErrorCodes.CreditNotAllowed, CreditRules.CheckAdjustment(archived, 1000m, "x").Error.Code);
    }

    [Fact]
    public async Task ChargeSale_ForAnArchivedCustomer_IsRefused_ButTheReversalOfAnEarlierChargeStillWorks()
    {
        var repository = Substitute.For<ICustomerCreditRepository>();
        var customerId = Guid.NewGuid();
        var saleId = Guid.NewGuid();
        repository.LockAccountAsync(customerId, Arg.Any<CancellationToken>()).Returns(new CreditAccount(customerId, false, false, true, 500000m, 1000m, true));
        var charge = CustomerCreditEntry.Charge(customerId, saleId, 1000m, 1000m);
        repository.FindBySaleAsync(saleId, CreditEntryType.Charge, Arg.Any<CancellationToken>()).Returns(charge);
        var ledger = new OpenPos.Modules.Customers.Application.Credit.CustomerCreditLedgerService(repository, Substitute.For<ICustomersUnitOfWork>(), Substitute.For<OpenPos.Application.Abstractions.Events.IEventBus>());

        var charged = await ledger.ChargeSaleAsync(customerId, Guid.NewGuid(), 500m);
        var reversed = await ledger.ReverseSaleChargeAsync(saleId);

        Assert.Equal(ErrorCodes.CreditNotAllowed, charged.Error.Code);
        Assert.True(reversed.IsSuccess);
        repository.Received(1).Add(Arg.Is<CustomerCreditEntry>(entry => entry.Type == CreditEntryType.Reversal));
    }

    [Fact]
    public void CheckCharge_ForAnAnonymizedCustomer_FailsWithCreditNotAllowed() =>
        Assert.Equal(ErrorCodes.CreditNotAllowed, CreditRules.CheckCharge(Account(0m, anonymized: true), 1000m).Error.Code);

    [Fact]
    public void CheckPayment_UpToTheBalance_Succeeds() => Assert.True(CreditRules.CheckPayment(Account(250000m), 250000m).IsSuccess);

    [Fact]
    public void CheckPayment_AboveTheBalance_FailsWithOverpayment() =>
        Assert.Equal(ErrorCodes.CreditOverpayment, CreditRules.CheckPayment(Account(250000m), 250000.0001m).Error.Code);

    [Fact]
    public void CheckPayment_WhenThereIsNothingOwed_FailsWithOverpayment() =>
        Assert.Equal(ErrorCodes.CreditOverpayment, CreditRules.CheckPayment(Account(0m), 1m).Error.Code);

    [Fact]
    public void CheckPayment_ForTheSystemCustomer_FailsWithCreditNotAllowed() =>
        Assert.Equal(ErrorCodes.CreditNotAllowed, CreditRules.CheckPayment(Account(0m, system: true), 1m).Error.Code);

    [Theory]
    [InlineData(0, "reason")]
    [InlineData(10, null)]
    [InlineData(10, "  ")]
    [InlineData(1.00001, "reason")]
    public void CheckAdjustment_WithoutAmountOrReasonOrWithTooManyDecimals_IsAValidationError(double amount, string? reason) =>
        Assert.Equal(ErrorCodes.ValidationFailed, CreditRules.CheckAdjustment(Account(0m), (decimal)amount, reason).Error.Code);

    [Fact]
    public void CheckAdjustment_Negative_IsAllowedEvenBelowZeroBalance() => Assert.True(CreditRules.CheckAdjustment(Account(0m), -5000m, "Saldo a favor").IsSuccess);

    [Fact]
    public void SetCredit_StoresTheSettings()
    {
        var customer = NewCustomer();

        Assert.False(customer.CreditEnabled);
        Assert.True(customer.SetCredit(true, 500000m).IsSuccess);
        Assert.True(customer.CreditEnabled);
        Assert.Equal(500000m, customer.CreditLimit);
    }

    [Fact]
    public void SetCredit_WithANegativeLimit_Fails()
    {
        var customer = NewCustomer();

        Assert.Equal(ErrorCodes.ValidationFailed, customer.SetCredit(true, -1m).Error.Code);
        Assert.False(customer.CreditEnabled);
    }

    [Fact]
    public void SetCredit_ForTheSystemCustomer_FailsWithCreditNotAllowed() =>
        Assert.Equal(ErrorCodes.CreditNotAllowed, Customer.CreateSystemCustomer(Guid.CreateVersion7(), "Consumidor final").SetCredit(true, 1000m).Error.Code);

    [Fact]
    public void SetCredit_ForAnAnonymizedCustomer_FailsWithCreditNotAllowed()
    {
        var customer = NewCustomer();
        customer.SetCredit(true, 1000m);
        customer.Anonymize(Now);

        Assert.False(customer.CreditEnabled);
        Assert.Equal(ErrorCodes.CreditNotAllowed, customer.SetCredit(true, 1000m).Error.Code);
    }

    [Fact]
    public void Entries_CarryTheirKindAndBalance()
    {
        var customerId = Guid.CreateVersion7();
        var saleId = Guid.CreateVersion7();

        var charge = CustomerCreditEntry.Charge(customerId, saleId, 150000m, 450000m);
        var reversal = CustomerCreditEntry.Reversal(customerId, saleId, 150000m, 300000m);
        var adjustment = CustomerCreditEntry.Adjustment(customerId, -1000m, 299000m, "  Descuento  ");

        Assert.Equal(CreditEntryType.Charge, charge.Type);
        Assert.Equal(saleId, reversal.SaleId);
        Assert.Equal("Descuento", adjustment.Note);
        Assert.Equal(-1000m, adjustment.Amount);
    }
}
