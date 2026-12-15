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
    private readonly IAuditLog audit = Substitute.For<IAuditLog>();
    private readonly IEventBus events = Substitute.For<IEventBus>();
    private readonly CustomerMergeService service;

    public CustomerMergeTests()
    {
        sales.ReassignAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(3);
        service = new CustomerMergeService(customers, credit, loyalty, unitOfWork, sales, audit, events);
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

    private Customer StoredWithContact(string name, string? documentNumber, string? phone, string? email)
    {
        var customer = Customer.Create(null, Now, CustomerType.Person, name, documentNumber is null ? null : "CC", documentNumber, phone, email, null, null, null, false, null, null, null).Value;
        customers.GetAsync(customer.Id, Arg.Any<CancellationToken>()).Returns(customer);
        return customer;
    }

    /// <summary>A customer merged before Archive cleared the contact: archived and still holding it.</summary>
    private static void MarkArchivedKeepingContact(Customer customer) =>
        typeof(Customer).GetProperty(nameof(Customer.Status))!.SetValue(customer, CustomerStatus.Archived);

    [Fact]
    public async Task A_merge_moves_the_document_phone_and_email_the_target_lacks_and_clears_the_duplicate_first()
    {
        var duplicate = StoredWithContact("Duplicado", "777", "+573001112233", "dup@example.com");
        var target = StoredWithContact("Existente", null, null, null);
        var saved = new List<(string? DuplicatePhone, string? TargetPhone)>();
        unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            saved.Add((duplicate.PhoneE164, target.PhoneE164));
            return Task.CompletedTask;
        });

        var result = await service.MergeAsync(duplicate.Id, target.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(("CC", "777", "+573001112233", "dup@example.com"), (target.DocumentType, target.DocumentNumber, target.PhoneE164, target.Email));
        Assert.Equal((null, null, null, null), (duplicate.DocumentType, duplicate.DocumentNumber, duplicate.PhoneE164, duplicate.Email));
        Assert.Equal("duplicado", duplicate.SearchText);
        Assert.Contains("777", target.SearchText, StringComparison.Ordinal);
        Assert.Equal([(null, null), (null, "+573001112233")], saved);
        await events.Received(1).PublishAsync(Arg.Is<OpenPos.Modules.Customers.Contracts.Events.CustomerUpdated>(e => e.CustomerId == target.Id && e.ChangedFields.SequenceEqual(new[] { "merged", "document_type", "document_number", "phone", "email" })), cancellationToken: Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_merge_keeps_what_the_target_has_and_does_not_move_a_value_another_customer_holds()
    {
        var duplicate = StoredWithContact("Duplicado", "777", "+573001112233", "dup@example.com");
        var target = StoredWithContact("Existente", null, "+573009990000", null);
        customers.FindDuplicateAsync(null, null, null, "dup@example.com", target.Id, Arg.Any<CancellationToken>()).Returns(new CustomerDuplicate(Guid.NewGuid(), "email"));

        var result = await service.MergeAsync(duplicate.Id, target.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(("777", "+573009990000", null), (target.DocumentNumber, target.PhoneE164, target.Email));
        Assert.Equal((null, null, null), (duplicate.DocumentNumber, duplicate.PhoneE164, duplicate.Email));
    }

    [Fact]
    public async Task A_contact_that_changed_between_the_read_and_the_locks_is_retried_without_merging()
    {
        var duplicate = StoredWithContact("Duplicado", null, null, null);
        var target = StoredWithContact("Existente", null, null, null);
        customers.ReloadAsync(duplicate, Arg.Any<CancellationToken>()).Returns(_ =>
        {
            duplicate.Update(new CustomerPatch(PhoneE164: Patchable<string?>.Of("+573001112233")), Now);
            return Task.CompletedTask;
        });

        var result = await service.MergeAsync(duplicate.Id, target.Id);

        Assert.Equal(ErrorCodes.VersionMismatch, result.Error.Code);
        Assert.Equal(CustomerStatus.Active, duplicate.Status);
        unitOfWork.Received(1).DiscardChanges();
    }

    [Fact]
    public async Task Releasing_an_archived_duplicate_moves_its_contact_to_the_target_and_is_idempotent()
    {
        var duplicate = StoredWithContact("Duplicado", "777", "+573001112233", null);
        var target = StoredWithContact("Existente", null, null, null);
        MarkArchivedKeepingContact(duplicate);

        Assert.True((await service.ReleaseArchivedContactAsync(duplicate.Id, target.Id)).IsSuccess);
        Assert.True((await service.ReleaseArchivedContactAsync(duplicate.Id, target.Id)).IsSuccess);

        Assert.Equal(("777", "+573001112233"), (target.DocumentNumber, target.PhoneE164));
        Assert.Equal((null, null), (duplicate.DocumentNumber, duplicate.PhoneE164));
        await unitOfWork.Received(2).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Releasing_ignores_an_active_or_missing_duplicate_and_only_clears_when_the_target_cannot_receive()
    {
        var active = StoredWithContact("Activo", null, "+573001112233", null);
        var archived = StoredWithContact("Archivado", null, "+573004445566", null);
        MarkArchivedKeepingContact(archived);
        var archivedTarget = Stored();
        archivedTarget.Archive();

        Assert.True((await service.ReleaseArchivedContactAsync(active.Id, Guid.NewGuid())).IsSuccess);
        Assert.True((await service.ReleaseArchivedContactAsync(Guid.NewGuid(), Guid.NewGuid())).IsSuccess);
        Assert.Equal("+573001112233", active.PhoneE164);
        Assert.True((await service.ReleaseArchivedContactAsync(archived.Id, archivedTarget.Id)).IsSuccess);

        Assert.Null(archived.PhoneE164);
        Assert.Equal(CustomerStatus.Archived, archived.Status);
        Assert.Null(archivedTarget.PhoneE164);
    }

    [Fact]
    public async Task Releasing_anonymizes_an_archived_duplicate_without_contact_when_its_target_was_anonymized_and_audits_it()
    {
        var duplicate = StoredWithContact("Ana Pérez", null, null, null);
        duplicate.Archive();
        var target = Stored();
        target.Anonymize(Now);

        Assert.True((await service.ReleaseArchivedContactAsync(duplicate.Id, target.Id)).IsSuccess);

        Assert.Equal(CustomerStatus.Anonymized, duplicate.Status);
        Assert.Equal(Customer.AnonymizedName, duplicate.FullName);
        await audit.Received(1).RecordAsync(Arg.Is<AuditEntry>(entry => entry.Action == "customers.customer.anonymized" && entry.EntityId == duplicate.Id.ToString()), Arg.Any<CancellationToken>());
        await events.Received(1).PublishAsync(Arg.Is<OpenPos.Modules.Customers.Contracts.Events.CustomerAnonymized>(e => e.CustomerId == duplicate.Id), cancellationToken: Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Releasing_an_archived_duplicate_without_contact_does_nothing_when_its_target_is_not_anonymized()
    {
        var duplicate = StoredWithContact("Ana Pérez", null, null, null);
        duplicate.Archive();
        var target = Stored();

        Assert.True((await service.ReleaseArchivedContactAsync(duplicate.Id, target.Id)).IsSuccess);

        Assert.Equal(CustomerStatus.Archived, duplicate.Status);
        await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await events.DidNotReceive().PublishAsync(Arg.Any<OpenPos.Modules.Customers.Contracts.Events.CustomerAnonymized>(), cancellationToken: Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Setting_the_phone_locks_the_incoming_phone_and_the_current_contact_in_one_call_before_the_reload()
    {
        var customer = StoredWithContact("Ana", "777", "+573009990000", "ana@example.com");
        IReadOnlyCollection<string>? locked = null;
        await customers.LockKeysAsync(Arg.Do<IReadOnlyCollection<string>>(keys => locked = keys), Arg.Any<CancellationToken>());

        var result = await service.SetPhoneAsync(customer.Id, "+573001112233");

        Assert.True(result.IsSuccess);
        Assert.NotNull(locked);
        Assert.Contains(CustomerInputNormalizer.LockKeys(null, null, "+573001112233", null).Single(), locked);
        Assert.All(CustomerInputNormalizer.LockKeys("CC", "777", "+573009990000", "ana@example.com"), key => Assert.Contains(key, locked));
        Received.InOrder(() =>
        {
            customers.LockKeysAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>());
            customers.ReloadAsync(customer, Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task Setting_the_phone_of_a_customer_whose_contact_changed_under_the_locks_is_retried_without_saving()
    {
        var customer = Stored();
        customers.ReloadAsync(customer, Arg.Any<CancellationToken>()).Returns(_ =>
        {
            customer.Update(new CustomerPatch(Email: Patchable<string?>.Of("nuevo@example.com")), Now);
            return Task.CompletedTask;
        });

        var result = await service.SetPhoneAsync(customer.Id, "+573001112233");

        Assert.Equal(ErrorCodes.VersionMismatch, result.Error.Code);
        unitOfWork.Received(1).DiscardChanges();
        await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_merge_judges_the_target_after_reloading_it_under_the_locks()
    {
        var duplicate = Stored();
        var target = Stored();
        customers.ReloadAsync(target, Arg.Any<CancellationToken>()).Returns(_ =>
        {
            target.Archive();
            return Task.CompletedTask;
        });

        var result = await service.MergeAsync(duplicate.Id, target.Id);

        Assert.Equal(ErrorCodes.MergeNotAllowed, result.Error.Code);
        Assert.Equal(CustomerStatus.Active, duplicate.Status);
    }

    [Fact]
    public async Task Anonymizing_an_archived_customer_erases_it_audits_the_source_and_publishes_the_event_and_ignores_any_other()
    {
        var archived = StoredWithContact("Ana Pérez", null, null, null);
        archived.Archive();
        var active = Stored();
        credit.LockAccountAsync(archived.Id, Arg.Any<CancellationToken>()).Returns(new CreditAccount(archived.Id, false, false, false, 0m, 0m, true));

        Assert.True((await service.AnonymizeArchivedAsync(archived.Id)).IsSuccess);
        Assert.True((await service.AnonymizeArchivedAsync(archived.Id)).IsSuccess);
        Assert.True((await service.AnonymizeArchivedAsync(active.Id)).IsSuccess);
        Assert.True((await service.AnonymizeArchivedAsync(Guid.NewGuid())).IsSuccess);

        Assert.Equal(CustomerStatus.Anonymized, archived.Status);
        Assert.Equal(Customer.AnonymizedName, archived.FullName);
        Assert.Equal(CustomerStatus.Active, active.Status);
        await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await events.Received(1).PublishAsync(Arg.Is<OpenPos.Modules.Customers.Contracts.Events.CustomerAnonymized>(e => e.CustomerId == archived.Id), cancellationToken: Arg.Any<CancellationToken>());
    }
}
