// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.Customers;

/// <summary>POST /customers: only the name is mandatory (CLI-01 RN-1).</summary>
/// <param name="Id">The requested id (UUIDv7), or <c>null</c> to generate one.</param>
/// <param name="Type">Whether the customer is a person or a company.</param>
/// <param name="FullName">The full name.</param>
/// <param name="DocumentType">The identity document type.</param>
/// <param name="DocumentNumber">The identity document number as typed.</param>
/// <param name="Phone">The phone as typed (normalized to E.164).</param>
/// <param name="Email">The e-mail as typed (normalized to lower case).</param>
/// <param name="Address">The postal address.</param>
/// <param name="City">The city.</param>
/// <param name="TaxRegime">The tax regime.</param>
/// <param name="MarketingOptIn">Whether the customer consented to marketing.</param>
/// <param name="PrivacyPolicyVersion">The accepted privacy policy version.</param>
/// <param name="Notes">Free-form notes.</param>
/// <param name="FiscalData">Free-form fiscal data (a JSON object).</param>
public sealed record CreateCustomerCommand(
    [property: ClientGeneratedId] Guid? Id,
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
/// <param name="Id">The customer id.</param>
/// <param name="ExpectedVersion">The version the client read (If-Match).</param>
/// <param name="FullName">The new full name, or <c>null</c> to keep it.</param>
/// <param name="Type">The new customer type, or <c>null</c> to keep it.</param>
/// <param name="DocumentType">The new identity document type.</param>
/// <param name="DocumentNumber">The new identity document number as typed.</param>
/// <param name="Phone">The new phone as typed.</param>
/// <param name="Email">The new e-mail as typed.</param>
/// <param name="Address">The new postal address.</param>
/// <param name="City">The new city.</param>
/// <param name="TaxRegime">The new tax regime.</param>
/// <param name="MarketingOptIn">The new marketing consent, or <c>null</c> to keep it.</param>
/// <param name="PrivacyPolicyVersion">The accepted privacy policy version.</param>
/// <param name="Notes">The new free-form notes.</param>
/// <param name="FiscalData">The new free-form fiscal data (a JSON object).</param>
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
/// <param name="Id">The customer id.</param>
[Audited(PermissionCodes.CustomersDelete)]
public sealed record AnonymizeCustomerCommand(Guid Id) : ICommand<CustomerDto>;
