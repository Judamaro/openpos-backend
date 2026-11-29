// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Domain;

/// <summary>
/// The fields of a PATCH. Values are already normalized by the caller (phone in E.164, e-mail in lower case, validated document);
/// <c>null</c> or an unset <see cref="Patchable{T}"/> leaves the field alone, and a set empty value clears it.
/// </summary>
/// <param name="FullName">The new full name, or <c>null</c> to keep it.</param>
/// <param name="Type">The new customer type, or <c>null</c> to keep it.</param>
/// <param name="DocumentType">The new identity document type.</param>
/// <param name="DocumentNumber">The new identity document number (already normalized).</param>
/// <param name="PhoneE164">The new phone in E.164 format.</param>
/// <param name="Email">The new e-mail address (lower case).</param>
/// <param name="Address">The new postal address.</param>
/// <param name="City">The new city.</param>
/// <param name="TaxRegime">The new tax regime.</param>
/// <param name="MarketingOptIn">The new marketing consent, or <c>null</c> to keep it.</param>
/// <param name="PrivacyPolicyVersion">The version of the privacy policy the customer accepted.</param>
/// <param name="Notes">The new free-form notes.</param>
/// <param name="FiscalDataJson">The new free-form fiscal data (a JSON object).</param>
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
