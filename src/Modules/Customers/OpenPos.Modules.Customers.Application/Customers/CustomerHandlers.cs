// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text.Json;
using FluentValidation;
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Events;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Modules.Customers.Application.Abstractions;
using OpenPos.Modules.Customers.Application.Services;
using OpenPos.Modules.Customers.Contracts.Events;
using OpenPos.Modules.Customers.Domain;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.Time;

namespace OpenPos.Modules.Customers.Application.Customers;

/// <summary>A customer as the API shows it.</summary>
public sealed record CustomerDto(
    Guid Id,
    CustomerType Type,
    string FullName,
    string? DocumentType,
    string? DocumentNumber,
    string? PhoneE164,
    string? Email,
    string? Address,
    string? City,
    string? TaxRegime,
    bool MarketingOptIn,
    string? PrivacyPolicyVersion,
    DateTimeOffset? ConsentAt,
    string? Notes,
    bool IsSystem,
    CustomerStatus Status,
    DateTimeOffset? AnonymizedAt,
    JsonElement? FiscalData,
    DateTimeOffset CreatedAt,
    int Version) : IVersioned
{
    public static CustomerDto From(Customer c) =>
        new(
            c.Id,
            c.Type,
            c.FullName,
            c.DocumentType,
            c.DocumentNumber,
            c.PhoneE164,
            c.Email,
            c.Address,
            c.City,
            c.TaxRegime,
            c.MarketingOptIn,
            c.PrivacyPolicyVersion,
            c.ConsentAt,
            c.Notes,
            c.IsSystem,
            c.Status,
            c.AnonymizedAt,
            c.FiscalDataJson is { } json ? JsonDocument.Parse(json).RootElement.Clone() : null,
            c.CreatedAt,
            c.Version);
}

/// <summary>What the search returns: enough to pick a customer at the till.</summary>
public sealed record CustomerSearchResultDto(Guid Id, string FullName, string? DocumentType, string? DocumentNumber, string? PhoneE164, string? Email, bool IsSystem);

/// <summary>The data held about one person (CLI-01 export): the customer record with its consent. Purchase history is exported by Reporting.</summary>
public sealed record CustomerExportDto(DateTimeOffset ExportedAt, CustomerDto Customer);

public sealed record SearchCustomersQuery(string? Q, int? Limit) : IQuery<IReadOnlyList<CustomerSearchResultDto>>;

public sealed record GetCustomerQuery(Guid Id) : IQuery<CustomerDto>;

public sealed record ExportCustomerQuery(Guid Id) : IQuery<CustomerExportDto>;

/// <summary>POST /customers: only the name is mandatory (CLI-01 RN-1).</summary>
public sealed record CreateCustomerCommand(
    Guid? Id,
    CustomerType Type,
    string? FullName,
    string? DocumentType,
    string? DocumentNumber,
    string? Phone,
    string? Email,
    string? Address,
    string? City,
    string? TaxRegime,
    bool MarketingOptIn,
    string? PrivacyPolicyVersion,
    string? Notes,
    JsonElement? FiscalData) : ICommand<CustomerDto>;

/// <summary>PATCH /customers/{id}: unset fields stay, a field sent as null (or empty) is cleared.</summary>
public sealed record UpdateCustomerCommand(
    Guid Id,
    int ExpectedVersion,
    string? FullName,
    CustomerType? Type,
    Patchable<string?> DocumentType,
    Patchable<string?> DocumentNumber,
    Patchable<string?> Phone,
    Patchable<string?> Email,
    Patchable<string?> Address,
    Patchable<string?> City,
    Patchable<string?> TaxRegime,
    bool? MarketingOptIn,
    Patchable<string?> PrivacyPolicyVersion,
    Patchable<string?> Notes,
    Patchable<JsonElement?> FiscalData) : ICommand<CustomerDto>;

/// <summary>Deleting a customer is erasing their personal data; the id and the sales that point at it remain (CLI-01 RN-6).</summary>
[Audited(PermissionCodes.CustomersDelete)]
public sealed record AnonymizeCustomerCommand(Guid Id) : ICommand<CustomerDto>;

public sealed class CreateCustomerCommandValidator : AbstractValidator<CreateCustomerCommand>
{
    public CreateCustomerCommandValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Address).MaximumLength(300);
        RuleFor(x => x.City).MaximumLength(100);
        RuleFor(x => x.TaxRegime).MaximumLength(60);
        RuleFor(x => x.Notes).MaximumLength(1000);
        RuleFor(x => x.PrivacyPolicyVersion).MaximumLength(40);
    }
}

public sealed class SearchCustomersQueryValidator : AbstractValidator<SearchCustomersQuery>
{
    public SearchCustomersQueryValidator() => RuleFor(x => x.Q).MaximumLength(100);
}

internal sealed class CustomerHandlers(
    ICustomerRepository customers,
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
    public const int DefaultSearchLimit = 10;
    public const int MaxSearchLimit = 50;

    public async Task<Result<IReadOnlyList<CustomerSearchResultDto>>> Handle(SearchCustomersQuery query, CancellationToken cancellationToken)
    {
        var terms = CustomerSearchText.QueryTerms(query.Q);
        if (terms.Count == 0)
        {
            return Result<IReadOnlyList<CustomerSearchResultDto>>.Success([]);
        }

        var limit = query.Limit is null or < 1 ? DefaultSearchLimit : Math.Min(query.Limit.Value, MaxSearchLimit);
        var found = await customers.SearchAsync(terms, limit, cancellationToken);
        return Result<IReadOnlyList<CustomerSearchResultDto>>.Success(
            [.. found.Select(c => new CustomerSearchResultDto(c.Id, c.FullName, c.DocumentType, c.DocumentNumber, c.PhoneE164, c.Email, c.IsSystem))]);
    }

    public async Task<Result<CustomerDto>> Handle(GetCustomerQuery query, CancellationToken cancellationToken) =>
        await customers.GetAsync(query.Id, cancellationToken) is { } customer ? CustomerDto.From(customer) : Error.NotFound("Customer not found");

    public async Task<Result<CustomerExportDto>> Handle(ExportCustomerQuery query, CancellationToken cancellationToken) =>
        await customers.GetAsync(query.Id, cancellationToken) is { } customer
            ? new CustomerExportDto(clock.UtcNow, CustomerDto.From(customer))
            : Error.NotFound("Customer not found");

    public async Task<Result<CustomerDto>> Handle(CreateCustomerCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.FullName))
        {
            return Error.Validation("full_name", "is required", "required");
        }

        var phone = CustomerInputNormalizer.Phone(command.Phone);
        if (phone.IsFailure)
        {
            return phone.Error;
        }

        var email = CustomerInputNormalizer.EmailAddress(command.Email);
        if (email.IsFailure)
        {
            return email.Error;
        }

        var document = await normalizer.DocumentAsync(command.DocumentType, command.DocumentNumber, cancellationToken);
        if (document.IsFailure)
        {
            return document.Error;
        }

        var fiscal = FiscalJson(command.FiscalData);
        if (fiscal.IsFailure)
        {
            return fiscal.Error;
        }

        if (command.Id is { } requestedId && await customers.ExistsAsync(requestedId, cancellationToken))
        {
            return Error.Validation("id", "is already in use", "id_taken");
        }

        var duplicate = await CheckDuplicateAsync(document.Value.Type, document.Value.Number, phone.Value, email.Value, null, cancellationToken);
        if (duplicate.IsFailure)
        {
            return duplicate.Error;
        }

        var created = Customer.Create(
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

        var customer = created.Value;
        customers.Add(customer);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        // The audit trail is append-only and the data subject may be anonymized later: it records ids and field names, never the personal data.
        await audit.RecordAsync(new AuditEntry("customers.customer.created", "customer", customer.Id.ToString(), After: new { customer.Type, has_document = customer.DocumentNumber is not null }), cancellationToken);
        await events.PublishAsync(new CustomerCreated(customer.Id, customer.Type.ToString().ToUpperInvariant(), customer.FullName), cancellationToken: cancellationToken);
        return CustomerDto.From(customer);
    }

    public async Task<Result<CustomerDto>> Handle(UpdateCustomerCommand command, CancellationToken cancellationToken)
    {
        var customer = await customers.GetAsync(command.Id, cancellationToken);
        if (customer is null)
        {
            return Error.NotFound("Customer not found");
        }

        if (customer.IsSystem)
        {
            return Error.From(ErrorCodes.SystemCustomerImmutable, detail: "The system customer cannot be changed");
        }

        var version = customer.EnsureVersion(command.ExpectedVersion);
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
        var document = await normalizer.DocumentAsync(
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

        var target = documentChanged && document.IsSuccess ? document.Value : (customer.DocumentType, customer.DocumentNumber);
        var duplicate = await CheckDuplicateAsync(target.Item1, target.Item2, phone.Value, email.Value, customer.Id, cancellationToken);
        if (duplicate.IsFailure)
        {
            return duplicate.Error;
        }

        var patch = new CustomerPatch(
            command.FullName,
            command.Type,
            documentChanged ? Patchable<string?>.Of(target.Item1) : default,
            documentChanged ? Patchable<string?>.Of(target.Item2) : default,
            command.Phone.IsSet ? Patchable<string?>.Of(phone.Value) : default,
            command.Email.IsSet ? Patchable<string?>.Of(email.Value) : default,
            command.Address,
            command.City,
            command.TaxRegime,
            command.MarketingOptIn,
            command.PrivacyPolicyVersion,
            command.Notes,
            command.FiscalData.IsSet ? Patchable<string?>.Of(fiscal.Value) : default);

        var changed = customer.Update(patch, clock.UtcNow);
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

    public async Task<Result<CustomerDto>> Handle(AnonymizeCustomerCommand command, CancellationToken cancellationToken)
    {
        var customer = await customers.GetAsync(command.Id, cancellationToken);
        if (customer is null)
        {
            return Error.NotFound("Customer not found");
        }

        if (customer.IsAnonymized)
        {
            return CustomerDto.From(customer);
        }

        var anonymized = customer.Anonymize(clock.UtcNow);
        if (anonymized.IsFailure)
        {
            return anonymized.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("customers.customer.anonymized", "customer", customer.Id.ToString()), cancellationToken);
        await events.PublishAsync(new CustomerAnonymized(customer.Id), cancellationToken: cancellationToken);
        return CustomerDto.From(customer);
    }

    /// <summary>Locks the unique values, then looks for another customer that holds one of them (CLI-01 RN-2 and RN-3).</summary>
    private async Task<Result> CheckDuplicateAsync(string? documentType, string? documentNumber, string? phone, string? email, Guid? exceptId, CancellationToken cancellationToken)
    {
        await customers.LockKeysAsync(CustomerInputNormalizer.LockKeys(documentType, documentNumber, phone, email), cancellationToken);
        var duplicate = await customers.FindDuplicateAsync(documentType, documentNumber, phone, email, exceptId, cancellationToken);
        return duplicate is null
            ? Result.Success()
            : Error.From(ErrorCodes.CustomerDuplicate, detail: $"Another customer already has this {duplicate.Field}")
                .WithExtension("existing_id", duplicate.ExistingId)
                .WithExtension("field", duplicate.Field);
    }

    private static Result<string?> FiscalJson(JsonElement? fiscal)
    {
        if (fiscal is not { ValueKind: not (JsonValueKind.Null or JsonValueKind.Undefined) } element)
        {
            return Result<string?>.Success(null);
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            return Error.Validation("fiscal_data", "must be a JSON object", "invalid");
        }

        return Result<string?>.Success(element.GetRawText());
    }
}
