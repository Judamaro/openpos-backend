// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.ValueObjects;

namespace OpenPos.Modules.Customers.Domain;

public enum CustomerType
{
    Person,
    Company,
}

public enum CustomerStatus
{
    Active,
    Anonymized,
}

/// <summary>
/// The fields of a PATCH. Values are already normalized by the caller (phone in E.164, e-mail in lower case, validated document);
/// <c>null</c> or an unset <see cref="Patchable{T}"/> leaves the field alone, and a set empty value clears it.
/// </summary>
public sealed record CustomerPatch(
    string? FullName = null,
    CustomerType? Type = null,
    Patchable<string?> DocumentType = default,
    Patchable<string?> DocumentNumber = default,
    Patchable<string?> PhoneE164 = default,
    Patchable<string?> Email = default,
    Patchable<string?> Address = default,
    Patchable<string?> City = default,
    Patchable<string?> TaxRegime = default,
    bool? MarketingOptIn = null,
    Patchable<string?> PrivacyPolicyVersion = default,
    Patchable<string?> Notes = default,
    Patchable<string?> FiscalDataJson = default);

/// <summary>
/// A customer (CLI-01). Personal data is the minimum needed (Ley 1581 de 2012): only the name is mandatory. The system customer
/// "Consumidor final" cannot be changed. Deleting a customer is anonymizing it: the row and its id stay, the personal data goes.
/// </summary>
public sealed class Customer : AggregateRoot<Guid>
{
    public const string AnonymizedName = "Cliente anonimizado";

    private Customer()
    {
    }

    public CustomerType Type { get; private set; }

    public string FullName { get; private set; } = string.Empty;

    public string? DocumentType { get; private set; }

    public string? DocumentNumber { get; private set; }

    /// <summary>Phone in E.164 (<c>+573001234567</c>).</summary>
    public string? PhoneE164 { get; private set; }

    /// <summary>Always lower case.</summary>
    public string? Email { get; private set; }

    public string? Address { get; private set; }

    public string? City { get; private set; }

    public string? TaxRegime { get; private set; }

    public bool MarketingOptIn { get; private set; }

    public string? PrivacyPolicyVersion { get; private set; }

    /// <summary>When the consent (marketing opt-in or acceptance of the privacy policy) was given.</summary>
    public DateTimeOffset? ConsentAt { get; private set; }

    public string? Notes { get; private set; }

    public bool IsSystem { get; private set; }

    public CustomerStatus Status { get; private set; }

    public DateTimeOffset? AnonymizedAt { get; private set; }

    /// <summary>Free-form fiscal data (a JSON object) for fiscal plugins, e.g. the responsibilities of an electronic invoice.</summary>
    public string? FiscalDataJson { get; private set; }

    /// <summary>Lower-case, accent-free text the search runs over.</summary>
    public string SearchText { get; private set; } = string.Empty;

    public bool IsAnonymized => Status == CustomerStatus.Anonymized;

    /// <summary>The system customer as the Customers migration seeds it. Only tests need it in memory.</summary>
    internal static Customer CreateSystemCustomer(Guid id, string name) =>
        new() { Id = id, Type = CustomerType.Person, FullName = name, IsSystem = true, Status = CustomerStatus.Active, SearchText = CustomerSearchText.Build(name, null, null, null) };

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
            return Error.Validation("full_name", "is required", "required");
        }

        var applied = customer.Apply(patch, now);
        return applied.IsFailure ? applied.Error : customer;
    }

    /// <summary>Applies the patch and returns the names of the fields that changed.</summary>
    public Result<IReadOnlyList<string>> Update(CustomerPatch patch, DateTimeOffset now)
    {
        if (IsSystem)
        {
            return Error.From(ErrorCodes.SystemCustomerImmutable, detail: "The system customer cannot be changed");
        }

        if (IsAnonymized)
        {
            return Error.From(ErrorCodes.InvalidState, detail: "An anonymized customer cannot be changed");
        }

        return Apply(patch, now);
    }

    /// <summary>Erases the personal data (CLI-01 RN-6). The id stays so that the sales keep their link.</summary>
    public Result Anonymize(DateTimeOffset now)
    {
        if (IsSystem)
        {
            return Error.From(ErrorCodes.SystemCustomerImmutable, detail: "The system customer cannot be anonymized");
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
        Status = CustomerStatus.Anonymized;
        AnonymizedAt = now;
        SearchText = CustomerSearchText.Build(FullName, null, null, null);
        return Result.Success();
    }

    private Result<IReadOnlyList<string>> Apply(CustomerPatch patch, DateTimeOffset now)
    {
        var changed = new List<string>();

        if (patch.FullName is not null)
        {
            var name = patch.FullName.Trim();
            if (name.Length is 0 or > 200)
            {
                return Error.Validation("full_name", "is required (200 characters at most)", "required");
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
            return Error.Validation("document_number", "document_type and document_number go together", "invalid");
        }

        if (documentType is { Length: > 10 } || documentNumber is { Length: > 30 })
        {
            return Error.Validation("document_number", "is too long", "too_long");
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
                return Error.Validation(field, $"must not exceed {max} characters", "too_long");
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
            return Error.Validation("privacy_policy_version", "is required to record the consent", "required");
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
