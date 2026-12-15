// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.Customers;

/// <summary>Handlers of the customer requests (CLI-01): search, read, export, create, update and anonymize.</summary>
/// <param name="customers">The customer repository.</param>
/// <param name="credit">The credit repository, to check the balance before anonymizing.</param>
/// <param name="unitOfWork">The unit of work of the module.</param>
/// <param name="normalizer">Normalizes the phone, e-mail and document a client sends.</param>
/// <param name="clock">The clock.</param>
/// <param name="audit">The audit log.</param>
/// <param name="events">The integration event bus.</param>
internal sealed class CustomerHandlers(
    ICustomerRepository customers,
    ICustomerCreditRepository credit,
    ICustomersUnitOfWork unitOfWork,
    CustomerInputNormalizer normalizer,
    IClock clock,
    IAuditLog audit,
    IEventBus events) :
    IQueryHandler<SearchCustomersQuery, IReadOnlyList<CustomerSearchResultDto>>,
    IQueryHandler<GetCustomerQuery, CustomerDto>,
    IQueryHandler<ExportCustomerQuery, CustomerExportDto>,
    ICommandHandler<CreateCustomerCommand, CustomerDto>,
    ICommandHandler<UpdateCustomerCommand, CustomerDto>,
    ICommandHandler<AnonymizeCustomerCommand, CustomerDto>
{
    /// <summary>The number of results of a search that does not ask for a limit.</summary>
    public const int DefaultSearchLimit = 10;
    /// <summary>The most results a search returns.</summary>
    public const int MaxSearchLimit = 50;

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<CustomerSearchResultDto>>> Handle(SearchCustomersQuery query, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> terms = CustomerSearchText.QueryTerms(query.Q);
        if (terms.Count == 0)
        {
            return Result<IReadOnlyList<CustomerSearchResultDto>>.Success([]);
        }

        var limit = query.Limit is null or < 1 ? DefaultSearchLimit : Math.Min(query.Limit.Value, MaxSearchLimit);
        IReadOnlyList<Customer> found = await customers.SearchAsync(terms, limit, cancellationToken);
        return Result<IReadOnlyList<CustomerSearchResultDto>>.Success(
            [.. found.Select(customer => new CustomerSearchResultDto(customer.Id, customer.FullName, customer.DocumentType, customer.DocumentNumber, customer.PhoneE164, customer.Email, customer.IsSystem))]);
    }

    /// <inheritdoc />
    public async Task<Result<CustomerDto>> Handle(GetCustomerQuery query, CancellationToken cancellationToken) =>
        await customers.GetAsync(query.Id, cancellationToken) is { } customer ? CustomerDto.From(customer) : CustomerErrors.NotFound();

    /// <inheritdoc />
    public async Task<Result<CustomerExportDto>> Handle(ExportCustomerQuery query, CancellationToken cancellationToken)
    {
        if (await customers.GetAsync(query.Id, cancellationToken) is not { } customer)
        {
            return CustomerErrors.NotFound();
        }

        // Personal data leaves the system (habeas data): the export is audited (SEG-01 RN-1).
        await audit.RecordAsync(new AuditEntry("customers.customer.exported", "customer", customer.Id.ToString()), cancellationToken);
        return new CustomerExportDto(clock.UtcNow, CustomerDto.From(customer));
    }

    /// <inheritdoc />
    public async Task<Result<CustomerDto>> Handle(CreateCustomerCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.FullName))
        {
            return CustomerErrors.FullNameRequired();
        }

        Result<string?> phone = CustomerInputNormalizer.Phone(command.Phone);
        if (phone.IsFailure)
        {
            return phone.Error;
        }

        Result<string?> email = CustomerInputNormalizer.EmailAddress(command.Email);
        if (email.IsFailure)
        {
            return email.Error;
        }

        Result<(string? Type, string? Number)> document = await normalizer.DocumentAsync(command.DocumentType, command.DocumentNumber, cancellationToken);
        if (document.IsFailure)
        {
            return document.Error;
        }

        Result<string?> fiscal = FiscalJson(command.FiscalData);
        if (fiscal.IsFailure)
        {
            return fiscal.Error;
        }

        if (command.Id is { } requestedId && await customers.ExistsAsync(requestedId, cancellationToken))
        {
            return CustomerErrors.IdTaken();
        }

        Result duplicate = await CheckDuplicateAsync(document.Value.Type, document.Value.Number, phone.Value, email.Value, null, cancellationToken);
        if (duplicate.IsFailure)
        {
            return duplicate.Error;
        }

        Result<Customer> created = Customer.Create(
            command.Id,
            clock.UtcNow,
            command.Type,
            command.FullName,
            document.Value.Type,
            document.Value.Number,
            phone.Value,
            email.Value,
            command.Address,
            command.City,
            command.TaxRegime,
            command.MarketingOptIn,
            command.PrivacyPolicyVersion,
            command.Notes,
            fiscal.Value);
        if (created.IsFailure)
        {
            return created.Error;
        }

        Customer customer = created.Value;
        customers.Add(customer);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        // The audit trail is append-only and the data subject may be anonymized later: it records ids and field names, never the personal data.
        await audit.RecordAsync(new AuditEntry("customers.customer.created", "customer", customer.Id.ToString(), After: new { customer.Type, has_document = customer.DocumentNumber is not null }), cancellationToken);
        await events.PublishAsync(new CustomerCreated(customer.Id, customer.Type.ToString().ToUpperInvariant(), customer.FullName), cancellationToken: cancellationToken);
        return CustomerDto.From(customer);
    }

    /// <inheritdoc />
    public async Task<Result<CustomerDto>> Handle(UpdateCustomerCommand command, CancellationToken cancellationToken)
    {
        Customer? customer = await customers.GetAsync(command.Id, cancellationToken);
        if (customer is null)
        {
            return CustomerErrors.NotFound();
        }

        if (customer.IsSystem)
        {
            return CustomerErrors.SystemCustomerImmutable();
        }

        Result version = customer.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        var phone = command.Phone.IsSet ? CustomerInputNormalizer.Phone(command.Phone.Value) : Result<string?>.Success(customer.PhoneE164);
        if (phone.IsFailure)
        {
            return phone.Error;
        }

        var email = command.Email.IsSet ? CustomerInputNormalizer.EmailAddress(command.Email.Value) : Result<string?>.Success(customer.Email);
        if (email.IsFailure)
        {
            return email.Error;
        }

        // The document is validated as a pair, with what the customer already holds filling what the request leaves out.
        var documentChanged = command.DocumentType.IsSet || command.DocumentNumber.IsSet;
        Result<(string? Type, string? Number)> document = await normalizer.DocumentAsync(
            command.DocumentType.IsSet ? command.DocumentType.Value : customer.DocumentType,
            command.DocumentNumber.IsSet ? command.DocumentNumber.Value : customer.DocumentNumber,
            cancellationToken);
        if (documentChanged && document.IsFailure)
        {
            return document.Error;
        }

        var fiscal = command.FiscalData.IsSet ? FiscalJson(command.FiscalData.Value) : Result<string?>.Success(customer.FiscalDataJson);
        if (fiscal.IsFailure)
        {
            return fiscal.Error;
        }

        (string? Type, string? Number) target = documentChanged && document.IsSuccess ? document.Value : (customer.DocumentType, customer.DocumentNumber);
        // The values the customer holds now are locked too, in the same sorted call: a push that locked the old phone and found this customer as its
        // owner (ADR 0017 §13) must commit before the phone is cleared or replaced, or it would conflict against a contact that is no longer there.
        Result duplicate = await CheckDuplicateAsync(target.Type, target.Number, phone.Value, email.Value, customer.Id, cancellationToken, ContactLockKeys(customer));
        if (duplicate.IsFailure)
        {
            return duplicate.Error;
        }

        var patch = new CustomerPatch(
            command.FullName,
            command.Type,
            documentChanged ? Patchable<string?>.Of(target.Type) : default,
            documentChanged ? Patchable<string?>.Of(target.Number) : default,
            command.Phone.IsSet ? Patchable<string?>.Of(phone.Value) : default,
            command.Email.IsSet ? Patchable<string?>.Of(email.Value) : default,
            command.Address,
            command.City,
            command.TaxRegime,
            command.MarketingOptIn,
            command.PrivacyPolicyVersion,
            command.Notes,
            command.FiscalData.IsSet ? Patchable<string?>.Of(fiscal.Value) : default);

        Result<IReadOnlyList<string>> changed = customer.Update(patch, clock.UtcNow);
        if (changed.IsFailure)
        {
            unitOfWork.DiscardChanges();
            return changed.Error;
        }

        if (changed.Value.Count == 0)
        {
            return CustomerDto.From(customer);
        }

        unitOfWork.SetExpectedVersion(customer, command.ExpectedVersion);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("customers.customer.updated", "customer", customer.Id.ToString(), After: new { changed_fields = changed.Value }), cancellationToken);
        await events.PublishAsync(new CustomerUpdated(customer.Id, changed.Value), cancellationToken: cancellationToken);
        return CustomerDto.From(customer);
    }

    /// <inheritdoc />
    public async Task<Result<CustomerDto>> Handle(AnonymizeCustomerCommand command, CancellationToken cancellationToken)
    {
        Customer? customer = await customers.GetAsync(command.Id, cancellationToken);
        if (customer is null)
        {
            return CustomerErrors.NotFound();
        }

        // Lock order (as in every writer of a contact): the advisory locks of the contact, then the row. An offline push that creates a duplicate takes the
        // same advisory locks until it commits (ADR 0017 §13), so it either commits its CUSTOMER_DUPLICATE conflict before the contact is cleared (the
        // event of this anonymization then redacts it) or waits and finds no owner.
        await customers.LockKeysAsync(ContactLockKeys(customer), cancellationToken);

        // The row lock, so a charge or a payment in flight settles before the balance is read (an anonymized customer cannot be charged or pay).
        if (await credit.LockAccountAsync(command.Id, cancellationToken) is null)
        {
            return CustomerErrors.NotFound();
        }

        // What was read before the locks may be stale: reload. Taking more advisory keys now would be out of sorted order and while holding the row (a
        // push takes the contact keys sorted and then reads the rows), so if the contact changed in between nothing more is locked: the caller retries.
        IReadOnlyCollection<string> lockedKeys = ContactLockKeys(customer);
        await customers.ReloadAsync(customer, cancellationToken);
        if (!ContactLockKeys(customer).All(lockedKeys.Contains))
        {
            unitOfWork.DiscardChanges();
            return CustomerErrors.ContactChangedConcurrently();
        }

        if (customer.IsAnonymized)
        {
            return CustomerDto.From(customer);
        }

        // The person is the customer it was merged into: anonymizing that one anonymizes this record (ADR 0017 section 13).
        if (customer.IsArchived)
        {
            return CustomerErrors.ArchivedCustomerNotAnonymizable();
        }

        if (await credit.GetBalanceAsync(customer.Id, cancellationToken) is var balance and not 0m)
        {
            return CustomerErrors.CreditBalanceOutstanding(balance);
        }

        Result anonymized = customer.Anonymize(clock.UtcNow);
        if (anonymized.IsFailure)
        {
            return anonymized.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("customers.customer.anonymized", "customer", customer.Id.ToString()), cancellationToken);
        await events.PublishAsync(new CustomerAnonymized(customer.Id), cancellationToken: cancellationToken);
        return CustomerDto.From(customer);
    }

    private static IReadOnlyCollection<string> ContactLockKeys(Customer customer) =>
        CustomerInputNormalizer.LockKeys(customer.DocumentType, customer.DocumentNumber, customer.PhoneE164, customer.Email?.ToLowerInvariant());

    /// <summary>Locks the unique values, then looks for another customer that holds one of them (CLI-01 RN-2 and RN-3).</summary>
    private async Task<Result> CheckDuplicateAsync(string? documentType, string? documentNumber, string? phone, string? email, Guid? exceptId, CancellationToken cancellationToken, IReadOnlyCollection<string>? alsoLock = null)
    {
        // One call for the target values and the extra ones, because the keys are sorted inside it (a single acquisition order for every writer).
        await customers.LockKeysAsync([.. CustomerInputNormalizer.LockKeys(documentType, documentNumber, phone, email).Union(alsoLock ?? [])], cancellationToken);
        CustomerDuplicate? duplicate = await customers.FindDuplicateAsync(documentType, documentNumber, phone, email, exceptId, cancellationToken);
        return duplicate is null
            ? Result.Success()
            : CustomerErrors.Duplicate(duplicate.Field, duplicate.ExistingId);
    }

    private static Result<string?> FiscalJson(JsonElement? fiscal)
    {
        if (fiscal is not { ValueKind: not (JsonValueKind.Null or JsonValueKind.Undefined) } element)
        {
            return Result<string?>.Success(null);
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            return CustomerErrors.FiscalDataNotObject();
        }

        return Result<string?>.Success(element.GetRawText());
    }
}
