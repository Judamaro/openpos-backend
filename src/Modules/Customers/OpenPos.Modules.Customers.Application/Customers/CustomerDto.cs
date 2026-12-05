// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.Customers;

/// <summary>A customer as the API shows it.</summary>
/// <param name="Id">The customer id.</param>
/// <param name="Type">Whether the customer is a person or a company.</param>
/// <param name="FullName">The full name.</param>
/// <param name="DocumentType">The identity document type.</param>
/// <param name="DocumentNumber">The normalized identity document number.</param>
/// <param name="PhoneE164">The phone in E.164 format.</param>
/// <param name="Email">The e-mail address in lower case.</param>
/// <param name="Address">The postal address.</param>
/// <param name="City">The city.</param>
/// <param name="TaxRegime">The tax regime.</param>
/// <param name="MarketingOptIn">Whether the customer consented to marketing.</param>
/// <param name="PrivacyPolicyVersion">The accepted privacy policy version.</param>
/// <param name="ConsentAt">When the consent was given.</param>
/// <param name="Notes">Free-form notes.</param>
/// <param name="IsSystem">Whether this is the system customer.</param>
/// <param name="Status">The lifecycle status.</param>
/// <param name="AnonymizedAt">When the personal data was erased.</param>
/// <param name="FiscalData">Free-form fiscal data (a JSON object).</param>
/// <param name="CreditEnabled">Whether the customer may buy on credit (CLI-04).</param>
/// <param name="CreditLimit">The credit limit.</param>
/// <param name="CreatedAt">When the customer was created.</param>
/// <param name="Version">The optimistic-concurrency version (ETag).</param>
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
    bool CreditEnabled,
    [property: MoneyString] decimal CreditLimit,
    DateTimeOffset CreatedAt,
    int Version) : IVersioned
{
    /// <summary>Projects a customer aggregate.</summary>
    /// <param name="customer">The customer.</param>
    /// <returns>The DTO.</returns>
    public static CustomerDto From(Customer customer) =>
        new(
            customer.Id,
            customer.Type,
            customer.FullName,
            customer.DocumentType,
            customer.DocumentNumber,
            customer.PhoneE164,
            customer.Email,
            customer.Address,
            customer.City,
            customer.TaxRegime,
            customer.MarketingOptIn,
            customer.PrivacyPolicyVersion,
            customer.ConsentAt,
            customer.Notes,
            customer.IsSystem,
            customer.Status,
            customer.AnonymizedAt,
            customer.FiscalDataJson is { } json ? JsonDocument.Parse(json).RootElement.Clone() : null,
            customer.CreditEnabled,
            customer.CreditLimit,
            customer.CreatedAt,
            customer.Version);
}
