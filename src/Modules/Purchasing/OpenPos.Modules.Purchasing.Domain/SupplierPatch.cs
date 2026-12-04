// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Domain;

/// <summary>Changes of a PATCH over a supplier: a null field stays as it is, an empty string clears an optional text.</summary>
/// <param name="Name">New name.</param>
/// <param name="TaxId">New tax id.</param>
/// <param name="Code">New code.</param>
/// <param name="Email">New e-mail address.</param>
/// <param name="Phone">New phone number.</param>
/// <param name="PaymentTermsDays">New payment terms in days.</param>
/// <param name="Notes">New notes.</param>
/// <param name="Status">New status: <c>ACTIVE</c> or <c>INACTIVE</c>.</param>
public sealed record SupplierPatch(
    string? Name,
    string? TaxId,
    string? Code,
    string? Email,
    string? Phone,
    int? PaymentTermsDays,
    string? Notes,
    string? Status);
