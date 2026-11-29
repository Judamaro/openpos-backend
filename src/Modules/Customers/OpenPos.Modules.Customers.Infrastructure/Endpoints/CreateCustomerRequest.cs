// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Endpoints;

/// <summary>POST body. Only <c>full_name</c> is mandatory. <c>phone</c> is normalized to E.164 (+57 by default), <c>email</c> to lower case.</summary>
/// <param name="Id">The requested id, or <c>null</c> to generate one.</param>
/// <param name="Type">Person or company; person by default.</param>
/// <param name="FullName">The full name.</param>
/// <param name="DocumentType">The identity document type.</param>
/// <param name="DocumentNumber">The identity document number.</param>
/// <param name="Phone">The phone, normalized to E.164.</param>
/// <param name="Email">The e-mail address.</param>
/// <param name="Address">The postal address.</param>
/// <param name="City">The city.</param>
/// <param name="TaxRegime">The tax regime.</param>
/// <param name="MarketingOptIn">Whether the customer consented to marketing.</param>
/// <param name="PrivacyPolicyVersion">The accepted privacy policy version.</param>
/// <param name="Notes">Free-form notes.</param>
/// <param name="FiscalData">Free-form fiscal data (a JSON object).</param>
public sealed record CreateCustomerRequest(
    Guid? Id,
    CustomerType? Type,
    string? FullName,
    string? DocumentType,
    string? DocumentNumber,
    string? Phone,
    string? Email,
    string? Address,
    string? City,
    string? TaxRegime,
    bool? MarketingOptIn,
    string? PrivacyPolicyVersion,
    string? Notes,
    JsonElement? FiscalData);
