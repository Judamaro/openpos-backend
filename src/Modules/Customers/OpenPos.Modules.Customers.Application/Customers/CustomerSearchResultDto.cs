// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.Customers;

/// <summary>What the search returns: enough to pick a customer at the till.</summary>
/// <param name="Id">The customer id.</param>
/// <param name="FullName">The full name.</param>
/// <param name="DocumentType">The identity document type.</param>
/// <param name="DocumentNumber">The normalized identity document number.</param>
/// <param name="PhoneE164">The phone in E.164 format.</param>
/// <param name="Email">The e-mail address.</param>
/// <param name="IsSystem">Whether this is the system customer.</param>
public sealed record CustomerSearchResultDto(Guid Id, string FullName, string? DocumentType, string? DocumentNumber, string? PhoneE164, string? Email, bool IsSystem);
