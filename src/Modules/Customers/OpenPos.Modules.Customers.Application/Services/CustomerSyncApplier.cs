// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.Services;

/// <summary>
/// <see cref="ICustomerSyncApplier"/>: the creation of CLI-01 with the policy of OFF-03 for the duplicates a terminal cannot see offline. It runs in the
/// transaction that Sync opened, so a rejected customer leaves nothing behind.
/// </summary>
/// <param name="customers">The customer repository.</param>
/// <param name="unitOfWork">The unit of work of the module.</param>
/// <param name="normalizer">Normalizes the phone, e-mail and document.</param>
/// <param name="clock">The clock.</param>
/// <param name="audit">The audit log.</param>
/// <param name="events">The integration event bus.</param>
internal sealed class CustomerSyncApplier(
    ICustomerRepository customers,
    ICustomersUnitOfWork unitOfWork,
    CustomerInputNormalizer normalizer,
    IClock clock,
    IAuditLog audit,
    IEventBus events) : ICustomerSyncApplier
{
    /// <inheritdoc />
    public async Task<Result<CustomerSyncOutcome>> ApplyAsync(OfflineCustomer customer, Guid terminalId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(customer.Name))
        {
            return Invalid(CustomerErrors.FullNameRequired());
        }

        Result<string?> phone = CustomerInputNormalizer.Phone(customer.Phone);
        if (phone.IsFailure)
        {
            return Invalid(phone.Error);
        }

        Result<string?> email = CustomerInputNormalizer.EmailAddress(customer.Email);
        if (email.IsFailure)
        {
            return Invalid(email.Error);
        }

        Result<(string? Type, string? Number)> document = await normalizer.DocumentAsync(customer.DocumentType, customer.DocumentNumber, cancellationToken);
        if (document.IsFailure)
        {
            return Invalid(document.Error);
        }

        if (await customers.ExistsAsync(customer.Id, cancellationToken))
        {
            return Error.From(ErrorCodes.CustomerInvalid, detail: "The customer id is already in use");
        }

        await customers.LockKeysAsync(CustomerInputNormalizer.LockKeys(document.Value.Type, document.Value.Number, phone.Value, email.Value), cancellationToken);
        if (document.Value.Number is not null
            && await customers.FindDuplicateAsync(document.Value.Type, document.Value.Number, null, null, null, cancellationToken) is { } sameDocument)
        {
            return new CustomerSyncOutcome(sameDocument.ExistingId, true, null);
        }

        var phoneOwner = phone.Value is null ? null : await customers.FindDuplicateAsync(null, null, phone.Value, null, null, cancellationToken);
        var emailOwner = email.Value is null ? null : await customers.FindDuplicateAsync(null, null, null, email.Value, null, cancellationToken);
        var created = Customer.Create(
            customer.Id,
            clock.UtcNow,
            CustomerType.Person,
            customer.Name,
            document.Value.Type,
            document.Value.Number,
            phoneOwner is null ? phone.Value : null,
            emailOwner is null ? email.Value : null,
            null,
            null,
            null,
            false,
            null,
            null,
            null);
        if (created.IsFailure)
        {
            return Invalid(created.Error);
        }

        var entity = created.Value;
        customers.Add(entity);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("customers.customer.created", "customer", entity.Id.ToString(), After: new { entity.Type, has_document = entity.DocumentNumber is not null, offline = true, source = "offline_sync", operator_claimed_by_terminal = true }, TerminalId: terminalId), cancellationToken);
        await events.PublishAsync(new CustomerCreated(entity.Id, entity.Type.ToString().ToUpperInvariant(), entity.FullName), cancellationToken: cancellationToken);

        CustomerSyncConflict? conflict = null;
        if (phoneOwner is not null || emailOwner is not null)
        {
            // The unique indexes keep the phone and the e-mail with the existing customer: what the terminal typed stays in the conflict for whoever resolves it.
            conflict = new CustomerSyncConflict(
                "CUSTOMER_DUPLICATE",
                new { id = entity.Id, name = customer.Name, document_type = document.Value.Type, document_number = document.Value.Number, phone = phone.Value, email = email.Value },
                new { phone_customer_id = phoneOwner?.ExistingId, email_customer_id = emailOwner?.ExistingId, created_without = new[] { phoneOwner is null ? null : "phone", emailOwner is null ? null : "email" }.Where(field => field is not null) });
        }

        return new CustomerSyncOutcome(entity.Id, false, conflict);
    }

    private static Error Invalid(Error error) =>
        Error.From(ErrorCodes.CustomerInvalid, detail: $"{error.Code}: {error.Detail}");
}
