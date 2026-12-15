// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Domain;

/// <summary>
/// A customer (CLI-01). Personal data is the minimum needed (Ley 1581 de 2012): only the name is mandatory. The system customer
/// "Consumidor final" cannot be changed. Deleting a customer is anonymizing it: the row and its id stay, the personal data goes.
/// </summary>
public sealed class Customer : AggregateRoot<Guid>
{
    /// <summary>The name an anonymized customer shows.</summary>
    public const string AnonymizedName = "Cliente anonimizado";

    /// <summary>Required by Entity Framework Core.</summary>
    private Customer()
    {
    }

    /// <summary>Gets whether the customer is a person or a company.</summary>
    public CustomerType Type { get; private set; }

    /// <summary>Gets the full name, the only mandatory personal datum.</summary>
    public string FullName { get; private set; } = string.Empty;

    /// <summary>Gets the identity document type (e.g. CC, NIT), or <c>null</c> when there is no document.</summary>
    public string? DocumentType { get; private set; }

    /// <summary>Gets the normalized identity document number, or <c>null</c> when there is no document.</summary>
    public string? DocumentNumber { get; private set; }

    /// <summary>Phone in E.164 (<c>+573001234567</c>).</summary>
    public string? PhoneE164 { get; private set; }

    /// <summary>Always lower case.</summary>
    public string? Email { get; private set; }

    /// <summary>Gets the postal address.</summary>
    public string? Address { get; private set; }

    /// <summary>Gets the city.</summary>
    public string? City { get; private set; }

    /// <summary>Gets the tax regime the customer belongs to.</summary>
    public string? TaxRegime { get; private set; }

    /// <summary>Gets whether the customer consented to marketing communications.</summary>
    public bool MarketingOptIn { get; private set; }

    /// <summary>Gets the version of the privacy policy the customer accepted.</summary>
    public string? PrivacyPolicyVersion { get; private set; }

    /// <summary>When the consent (marketing opt-in or acceptance of the privacy policy) was given.</summary>
    public DateTimeOffset? ConsentAt { get; private set; }

    /// <summary>Gets the free-form notes about the customer.</summary>
    public string? Notes { get; private set; }

    /// <summary>Gets whether this is the system customer "Consumidor final", which cannot be changed.</summary>
    public bool IsSystem { get; private set; }

    /// <summary>Gets the lifecycle status.</summary>
    public CustomerStatus Status { get; private set; }

    /// <summary>Gets when the personal data was erased, or <c>null</c> for an active customer.</summary>
    public DateTimeOffset? AnonymizedAt { get; private set; }

    /// <summary>Free-form fiscal data (a JSON object) for fiscal plugins, e.g. the responsibilities of an electronic invoice.</summary>
    public string? FiscalDataJson { get; private set; }

    /// <summary>Gets whether the customer may buy on credit (CLI-04); off by default.</summary>
    public bool CreditEnabled { get; private set; }

    /// <summary>Gets the credit limit: the most the customer may owe.</summary>
    public decimal CreditLimit { get; private set; }

    /// <summary>Lower-case, accent-free text the search runs over.</summary>
    public string SearchText { get; private set; } = string.Empty;

    /// <summary>Gets whether the personal data was erased.</summary>
    public bool IsAnonymized => Status == CustomerStatus.Anonymized;

    /// <summary>Gets whether the customer was merged into another one.</summary>
    public bool IsArchived => Status == CustomerStatus.Archived;

    /// <summary>The system customer as the Customers migration seeds it. Only tests need it in memory.</summary>
    /// <param name="id">The id of the customer.</param>
    /// <param name="name">The display name.</param>
    /// <returns>The system customer.</returns>
    internal static Customer CreateSystemCustomer(Guid id, string name) =>
        new() { Id = id, Type = CustomerType.Person, FullName = name, IsSystem = true, Status = CustomerStatus.Active, SearchText = CustomerSearchText.Build(name, null, null, null) };

    /// <summary>Creates a customer; only the name is mandatory (CLI-01 RN-1).</summary>
    /// <param name="id">The requested id, or <c>null</c> to generate one.</param>
    /// <param name="now">The current instant (consent moment).</param>
    /// <param name="type">Whether the customer is a person or a company.</param>
    /// <param name="fullName">The full name.</param>
    /// <param name="documentType">The identity document type.</param>
    /// <param name="documentNumber">The normalized identity document number.</param>
    /// <param name="phoneE164">The phone in E.164 format.</param>
    /// <param name="email">The e-mail address in lower case.</param>
    /// <param name="address">The postal address.</param>
    /// <param name="city">The city.</param>
    /// <param name="taxRegime">The tax regime.</param>
    /// <param name="marketingOptIn">Whether the customer consented to marketing.</param>
    /// <param name="privacyPolicyVersion">The accepted privacy policy version.</param>
    /// <param name="notes">Free-form notes.</param>
    /// <param name="fiscalDataJson">Free-form fiscal data (a JSON object).</param>
    /// <returns>The customer, or a validation error.</returns>
    public static Result<Customer> Create(
        Guid? id,
        DateTimeOffset now,
        CustomerType type,
        string? fullName,
        string? documentType,
        string? documentNumber,
        string? phoneE164,
        string? email,
        string? address,
        string? city,
        string? taxRegime,
        bool marketingOptIn,
        string? privacyPolicyVersion,
        string? notes,
        string? fiscalDataJson)
    {
        var customer = new Customer { Id = id ?? Guid.CreateVersion7(), Type = type, Status = CustomerStatus.Active };
        var patch = new CustomerPatch(
            fullName,
            null,
            Patchable<string?>.Of(documentType),
            Patchable<string?>.Of(documentNumber),
            Patchable<string?>.Of(phoneE164),
            Patchable<string?>.Of(email),
            Patchable<string?>.Of(address),
            Patchable<string?>.Of(city),
            Patchable<string?>.Of(taxRegime),
            marketingOptIn,
            Patchable<string?>.Of(privacyPolicyVersion),
            Patchable<string?>.Of(notes),
            Patchable<string?>.Of(fiscalDataJson));

        if (string.IsNullOrWhiteSpace(fullName))
        {
            return CustomerErrors.FullNameRequired();
        }

        Result<IReadOnlyList<string>> applied = customer.Apply(patch, now);
        return applied.IsFailure ? applied.Error : customer;
    }

    /// <summary>Applies the patch and returns the names of the fields that changed.</summary>
    /// <param name="patch">The fields to change.</param>
    /// <param name="now">The current instant (consent moment).</param>
    /// <returns>The wire names of the changed fields, or an error.</returns>
    public Result<IReadOnlyList<string>> Update(CustomerPatch patch, DateTimeOffset now)
    {
        if (IsSystem)
        {
            return CustomerErrors.SystemCustomerImmutable();
        }

        if (IsAnonymized)
        {
            return CustomerErrors.AnonymizedCustomerImmutable();
        }

        if (IsArchived)
        {
            return CustomerErrors.ArchivedCustomerImmutable();
        }

        return Apply(patch, now);
    }

    /// <summary>
    /// Archives the customer after it was merged into another one (OFF-03 RN-4): the name and the rest of the data stay, but the customer is no longer found or changed. The
    /// document, phone and e-mail are cleared (the merge gives them to the customer that absorbed it first, when it lacks them): an archived record that kept them would still be matched by the duplicate lookup
    /// (and by the unique indexes) and could copy personal data into a new conflict after the survivor was anonymized. The merge is irreversible.
    /// </summary>
    /// <returns>Success, or SYSTEM_CUSTOMER_IMMUTABLE / INVALID_STATE when the customer cannot be archived.</returns>
    public Result Archive()
    {
        if (IsSystem)
        {
            return CustomerErrors.SystemCustomerImmutable();
        }

        if (IsAnonymized || IsArchived)
        {
            return CustomerErrors.ArchivedCustomerImmutable();
        }

        ClearContact();
        Status = CustomerStatus.Archived;
        return Result.Success();
    }

    /// <summary>Clears the document, phone and e-mail of a customer that was archived before <see cref="Archive"/> did it (the contact was already given to the customer that absorbed it, if it could take it).</summary>
    /// <returns>Success, or MERGE_NOT_ALLOWED when the customer is not archived.</returns>
    public Result ReleaseArchivedContact()
    {
        if (!IsArchived)
        {
            return CustomerErrors.MergeNotAllowed("Only a merged (archived) customer releases its contact");
        }

        ClearContact();
        return Result.Success();
    }

    private void ClearContact()
    {
        DocumentType = null;
        DocumentNumber = null;
        PhoneE164 = null;
        Email = null;
        SearchText = CustomerSearchText.Build(FullName, null, null, null);
    }

    /// <summary>Erases the personal data (CLI-01 RN-6). The id stays so that the sales keep their link.</summary>
    /// <param name="now">The current instant.</param>
    /// <returns>Success, or SYSTEM_CUSTOMER_IMMUTABLE for the system customer.</returns>
    public Result Anonymize(DateTimeOffset now)
    {
        if (IsSystem)
        {
            return CustomerErrors.SystemCustomerNotAnonymizable();
        }

        FullName = AnonymizedName;
        Type = CustomerType.Person;
        DocumentType = null;
        DocumentNumber = null;
        PhoneE164 = null;
        Email = null;
        Address = null;
        City = null;
        TaxRegime = null;
        MarketingOptIn = false;
        PrivacyPolicyVersion = null;
        ConsentAt = null;
        Notes = null;
        FiscalDataJson = null;
        CreditEnabled = false;
        Status = CustomerStatus.Anonymized;
        AnonymizedAt = now;
        SearchText = CustomerSearchText.Build(FullName, null, null, null);
        return Result.Success();
    }

    /// <summary>Changes the credit settings (CLI-04 RN-1). The system customer and an anonymized customer cannot have credit.</summary>
    /// <param name="enabled">Whether the customer may buy on credit.</param>
    /// <param name="limit">The credit limit, zero or more.</param>
    /// <returns>Success, CREDIT_NOT_ALLOWED or a validation error.</returns>
    public Result SetCredit(bool enabled, decimal limit)
    {
        if (IsSystem)
        {
            return CustomerErrors.CreditNotAllowed("The system customer cannot have a credit account");
        }

        if (IsAnonymized)
        {
            return CustomerErrors.CreditNotAllowed("An anonymized customer cannot have a credit account");
        }

        if (limit < 0m || !CreditRules.IsValidScale(limit))
        {
            return CustomerErrors.CreditLimitInvalid();
        }

        CreditEnabled = enabled;
        CreditLimit = limit;
        return Result.Success();
    }

    private Result<IReadOnlyList<string>> Apply(CustomerPatch patch, DateTimeOffset now)
    {
        List<string> changed = [];

        if (patch.FullName is not null)
        {
            var name = patch.FullName.Trim();
            if (name.Length is 0 or > 200)
            {
                return CustomerErrors.FullNameInvalid();
            }

            if (name != FullName)
            {
                FullName = name;
                changed.Add("full_name");
            }
        }

        if (patch.Type is { } type && type != Type)
        {
            Type = type;
            changed.Add("type");
        }

        var documentType = Pick(patch.DocumentType, DocumentType);
        var documentNumber = Pick(patch.DocumentNumber, DocumentNumber);
        if ((documentType is null) != (documentNumber is null))
        {
            return CustomerErrors.DocumentPairIncomplete();
        }

        if (documentType is { Length: > 10 } || documentNumber is { Length: > 30 })
        {
            return CustomerErrors.DocumentTooLong();
        }

        var address = Pick(patch.Address, Address);
        var city = Pick(patch.City, City);
        var taxRegime = Pick(patch.TaxRegime, TaxRegime);
        var notes = Pick(patch.Notes, Notes);
        var fiscal = Pick(patch.FiscalDataJson, FiscalDataJson);
        foreach (var (field, value, max) in new (string, string?, int)[] { ("address", address, 300), ("city", city, 100), ("tax_regime", taxRegime, 60), ("notes", notes, 1000), ("fiscal_data", fiscal, 8192) })
        {
            if (value is not null && value.Length > max)
            {
                return CustomerErrors.FieldTooLong(field, max);
            }
        }

        Track(changed, "document_type", DocumentType, documentType);
        Track(changed, "document_number", DocumentNumber, documentNumber);
        Track(changed, "phone", PhoneE164, Pick(patch.PhoneE164, PhoneE164));
        Track(changed, "email", Email, Pick(patch.Email, Email));
        Track(changed, "address", Address, address);
        Track(changed, "city", City, city);
        Track(changed, "tax_regime", TaxRegime, taxRegime);
        Track(changed, "notes", Notes, notes);
        Track(changed, "fiscal_data", FiscalDataJson, fiscal);
        DocumentType = documentType;
        DocumentNumber = documentNumber;
        PhoneE164 = Pick(patch.PhoneE164, PhoneE164);
        Email = Pick(patch.Email, Email);
        Address = address;
        City = city;
        TaxRegime = taxRegime;
        Notes = notes;
        FiscalDataJson = fiscal;

        ApplyConsent(patch, now, changed);
        if (MarketingOptIn && string.IsNullOrEmpty(PrivacyPolicyVersion))
        {
            return CustomerErrors.PrivacyPolicyVersionRequired();
        }

        SearchText = CustomerSearchText.Build(FullName, DocumentNumber, PhoneE164, Email);
        return changed;
    }

    /// <summary>The consent moment moves when the opt-in or the policy version change (CLI-01 RN-4).</summary>
    private void ApplyConsent(CustomerPatch patch, DateTimeOffset now, List<string> changed)
    {
        var touched = false;
        if (patch.MarketingOptIn is { } optIn && optIn != MarketingOptIn)
        {
            MarketingOptIn = optIn;
            changed.Add("marketing_opt_in");
            touched = true;
        }

        if (patch.PrivacyPolicyVersion.IsSet)
        {
            var version = Clean(patch.PrivacyPolicyVersion.Value);
            if (version != PrivacyPolicyVersion)
            {
                PrivacyPolicyVersion = version;
                changed.Add("privacy_policy_version");
                touched = true;
            }
        }

        if (touched)
        {
            ConsentAt = MarketingOptIn || PrivacyPolicyVersion is not null ? now : null;
        }
    }

    private static string? Pick(Patchable<string?> patch, string? current) => patch.IsSet ? Clean(patch.Value) : current;

    private static void Track(List<string> changed, string field, string? before, string? after)
    {
        if (before != after)
        {
            changed.Add(field);
        }
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
