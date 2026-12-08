// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Contracts;

/// <summary>A customer as Sales needs it (receipt, sale header). An anonymized customer keeps its id and shows a neutral name.</summary>
/// <param name="Id">The customer id.</param>
/// <param name="DisplayName">The name to show; neutral for an anonymized customer.</param>
/// <param name="DocumentType">The identity document type.</param>
/// <param name="DocumentNumber">The normalized identity document number.</param>
/// <param name="IsSystem">Whether this is the system customer "Consumidor final".</param>
/// <param name="IsAnonymized">Whether the personal data was erased.</param>
/// <param name="IsArchived">Whether the customer was merged into another one (OFF-03): it cannot be assigned to a new sale.</param>
public sealed record CustomerSummary(
    Guid Id,
    string DisplayName,
    string? DocumentType,
    string? DocumentNumber,
    bool IsSystem,
    bool IsAnonymized,
    bool IsArchived = false);
