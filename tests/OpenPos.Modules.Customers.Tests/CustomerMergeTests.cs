// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Tests;

/// <summary>OFF-03 RN-4: merging a customer created offline into an existing one, and giving it the phone it typed.</summary>
public sealed class CustomerMergeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    private readonly ICustomerRepository customers = Substitute.For<ICustomerRepository>();
    private readonly ICustomerCreditRepository credit = Substitute.For<ICustomerCreditRepository>();
    private readonly ILoyaltyRepository loyalty = Substitute.For<ILoyaltyRepository>();
    private readonly ICustomersUnitOfWork unitOfWork = Substitute.For<ICustomersUnitOfWork>();
    private readonly ISaleCustomerReassignment sales = Substitute.For<ISaleCustomerReassignment>();
    private readonly CustomerMergeService service;

    public CustomerMergeTests()
    {
        sales.ReassignAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(3);
        service = new CustomerMergeService(customers, credit, loyalty, unitOfWork, sales, Substitute.For<IAuditLog>(), Substitute.For<IEventBus>());
    }

    private Customer Stored(string name = "Ana", string? phone = null)
    {
        var customer = Customer.Create(null, Now, CustomerType.Person, name, null, null, phone, null, null, null, null, false, null, null, null).Value;
        customers.GetAsync(customer.Id, Arg.Any<CancellationToken>()).Returns(customer);
        return customer;
    }

    [Fact]
    public async Task A_duplicate_without_credit_or_points_moves_its_sales_and_is_archived()
    {
        var duplicate = Stored("Duplicado");
        var target = Stored("Existente");

        var result = await service.MergeAsync(duplicate.Id, target.Id);

        Assert.True(result.IsSuccess);
        await sales.Received(1).ReassignAsync(duplicate.Id, target.Id, Arg.Any<CancellationToken>());
        Assert.Equal(CustomerStatus.Archived, duplicate.Status);
        Assert.Equal(CustomerStatus.Active, target.Status);
        await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_duplicate_with_any_store_credit_entry_is_refused_even_when_it_nets_to_zero()
    {
        var duplicate = Stored();
        var target = Stored();
        credit.HasEntriesAsync(duplicate.Id, Arg.Any<CancellationToken>()).Returns(true);
        credit.GetBalanceAsync(duplicate.Id, Arg.Any<CancellationToken>()).Returns(0m);

        var result = await service.MergeAsync(duplicate.Id, target.Id);

        Assert.Equal(ErrorCodes.MergeNotAllowed, result.Error.Code);
        await sales.DidNotReceiveWithAnyArgs().ReassignAsync(default, default);
        Assert.Equal(CustomerStatus.Active, duplicate.Status);
    }

    [Fact]
    public async Task A_duplicate_with_any_loyalty_ledger_entry_is_refused_even_when_it_nets_to_zero()
    {
        var duplicate = Stored();
        var target = Stored();
        loyalty.GetAccountAsync(duplicate.Id, Arg.Any<CancellationToken>()).Returns(new LoyaltyAccount(duplicate.Id, false, false, 0));
        loyalty.HasEntriesAsync(duplicate.Id, Arg.Any<CancellationToken>()).Returns(true);

        var result = await service.MergeAsync(duplicate.Id, target.Id);

        Assert.Equal(ErrorCodes.MergeNotAllowed, result.Error.Code);
        await sales.DidNotReceiveWithAnyArgs().ReassignAsync(default, default);
        Assert.Equal(CustomerStatus.Active, duplicate.Status);
    }

    [Fact]
    public async Task The_sales_of_the_duplicate_are_locked_before_the_customers()
    {
        var duplicate = Stored();
        var target = Stored();

        await service.MergeAsync(duplicate.Id, target.Id);

        Received.InOrder(() =>
        {
            sales.LockSalesAsync(duplicate.Id, Arg.Any<CancellationToken>());
            credit.LockAccountAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
            credit.LockAccountAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task A_default_target_is_judged_on_its_contact_as_read_under_the_lock()
    {
        var duplicate = Stored();
        var target = Stored(phone: "+573001112233");

        var stale = await service.MergeAsync(duplicate.Id, target.Id, new MergeContact("+573009998877", null));

        Assert.Equal(ErrorCodes.ValidationFailed, stale.Error.Code);
        await sales.DidNotReceiveWithAnyArgs().ReassignAsync(default, default);
        Assert.Equal(CustomerStatus.Active, duplicate.Status);
        Assert.True((await service.MergeAsync(duplicate.Id, target.Id, new MergeContact("+573001112233", null))).IsSuccess);
    }

    [Fact]
    public async Task A_missing_target_the_same_customer_or_an_archived_target_is_refused()
    {
        var duplicate = Stored();
        var archivedTarget = Stored();
        archivedTarget.Archive();

        Assert.Equal(ErrorCodes.MergeNotAllowed, (await service.MergeAsync(duplicate.Id, Guid.NewGuid())).Error.Code);
        Assert.Equal(ErrorCodes.MergeNotAllowed, (await service.MergeAsync(duplicate.Id, duplicate.Id)).Error.Code);
        Assert.Equal(ErrorCodes.MergeNotAllowed, (await service.MergeAsync(duplicate.Id, archivedTarget.Id)).Error.Code);
        Assert.Equal(ErrorCodes.NotFound, (await service.MergeAsync(Guid.NewGuid(), duplicate.Id)).Error.Code);
    }

    [Fact]
    public async Task The_phone_goes_to_the_customer_when_nobody_else_has_it()
    {
        var customer = Stored();

        var result = await service.SetPhoneAsync(customer.Id, "+573001112233");

        Assert.True(result.IsSuccess);
        Assert.Equal("+573001112233", customer.PhoneE164);
        await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_phone_that_another_customer_now_holds_is_phone_taken()
    {
        var customer = Stored();
        var owner = Guid.NewGuid();
        customers.FindDuplicateAsync(null, null, "+573001112233", null, customer.Id, Arg.Any<CancellationToken>()).Returns(new CustomerDuplicate(owner, "phone"));

        var result = await service.SetPhoneAsync(customer.Id, "+573001112233");

        Assert.Equal(ErrorCodes.PhoneTaken, result.Error.Code);
        Assert.Null(customer.PhoneE164);
        await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void An_archived_customer_cannot_be_changed_or_archived_again_and_the_system_customer_is_never_archived()
    {
        var customer = Stored();

        Assert.True(customer.Archive().IsSuccess);
        Assert.True(customer.IsArchived);
        Assert.True(customer.Archive().IsFailure);
        Assert.True(customer.Update(new CustomerPatch(FullName: "Otro"), Now).IsFailure);
        Assert.True(Customer.CreateSystemCustomer(Guid.NewGuid(), "Consumidor final").Archive().IsFailure);
    }

    [Fact]
    public void Archiving_clears_the_document_phone_and_email_and_the_search_text_but_keeps_the_name()
    {
        var customer = Customer.Create(null, Now, CustomerType.Person, "Ana Pérez", "CC", "12345", "+573001112233", "ana@example.com", "Calle 1", null, null, false, null, null, null).Value;

        Assert.True(customer.Archive().IsSuccess);

        Assert.Null(customer.DocumentType);
        Assert.Null(customer.DocumentNumber);
        Assert.Null(customer.PhoneE164);
        Assert.Null(customer.Email);
        Assert.Equal("Ana Pérez", customer.FullName);
        Assert.Equal("Calle 1", customer.Address);
        Assert.Equal(CustomerSearchText.Build("Ana Pérez", null, null, null), customer.SearchText);
        Assert.Equal("ana perez", customer.SearchText);
    }
}
