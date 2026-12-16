// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Tests;

/// <summary>Anonymizing takes the contact locks before the row and never takes more once it holds the row (a push takes them sorted).</summary>
public sealed class CustomerAnonymizeLockTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    private readonly ICustomerRepository customers = Substitute.For<ICustomerRepository>();
    private readonly ICustomerCreditRepository credit = Substitute.For<ICustomerCreditRepository>();
    private readonly ICustomersUnitOfWork unitOfWork = Substitute.For<ICustomersUnitOfWork>();
    private readonly IClock clock = Substitute.For<IClock>();
    private readonly CustomerHandlers handlers;

    public CustomerAnonymizeLockTests()
    {
        clock.UtcNow.Returns(Now);
        handlers = new CustomerHandlers(customers, credit, unitOfWork, null!, clock, Substitute.For<IAuditLog>(), Substitute.For<IEventBus>());
    }

    [Fact]
    public async Task A_contact_that_changed_before_the_row_lock_is_a_retryable_failure_and_no_more_keys_are_locked()
    {
        var customer = Customer.Create(null, Now, CustomerType.Person, "Ana", null, null, "+573001112233", null, null, null, null, false, null, null, null).Value;
        customers.GetAsync(customer.Id, Arg.Any<CancellationToken>()).Returns(customer);
        credit.LockAccountAsync(customer.Id, Arg.Any<CancellationToken>()).Returns(new CreditAccount(customer.Id, false, false, false, 0m, 0m));
        customers.ReloadAsync(customer, Arg.Any<CancellationToken>()).Returns(_ =>
        {
            customer.Update(new CustomerPatch(PhoneE164: Patchable<string?>.Of("+573009998877")), Now);
            return Task.CompletedTask;
        });

        var result = await handlers.Handle(new AnonymizeCustomerCommand(customer.Id), CancellationToken.None);

        Assert.Equal(ErrorCodes.VersionMismatch, result.Error.Code);
        await customers.Received(1).LockKeysAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>());
        unitOfWork.Received(1).DiscardChanges();
        await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task An_unchanged_contact_anonymizes_with_a_single_lock_call()
    {
        var customer = Customer.Create(null, Now, CustomerType.Person, "Ana", null, null, "+573001112233", null, null, null, null, false, null, null, null).Value;
        customers.GetAsync(customer.Id, Arg.Any<CancellationToken>()).Returns(customer);
        credit.LockAccountAsync(customer.Id, Arg.Any<CancellationToken>()).Returns(new CreditAccount(customer.Id, false, false, false, 0m, 0m));

        var result = await handlers.Handle(new AnonymizeCustomerCommand(customer.Id), CancellationToken.None);

        Assert.True(result.IsSuccess);
        await customers.Received(1).LockKeysAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>());
    }
}
