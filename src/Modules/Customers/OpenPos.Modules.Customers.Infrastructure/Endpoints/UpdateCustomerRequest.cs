// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Endpoints;

/// <summary>PATCH body: a <see cref="Patchable{T}"/> field that is absent is left alone and one sent as null is cleared.</summary>
/// <param name="FullName">The new full name.</param>
/// <param name="Type">The new type.</param>
/// <param name="DocumentType">The identity document type.</param>
/// <param name="DocumentNumber">The identity document number.</param>
/// <param name="Phone">The phone.</param>
/// <param name="Email">The e-mail address.</param>
/// <param name="Address">The postal address.</param>
/// <param name="City">The city.</param>
/// <param name="TaxRegime">The tax regime.</param>
/// <param name="MarketingOptIn">Whether the customer consented to marketing.</param>
/// <param name="PrivacyPolicyVersion">The accepted privacy policy version.</param>
/// <param name="Notes">Free-form notes.</param>
/// <param name="FiscalData">Free-form fiscal data (a JSON object).</param>
public sealed record UpdateCustomerRequest(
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
    Patchable<JsonElement?> FiscalData);
