// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Application.Suppliers;

/// <summary>A supplier as returned by the API.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Name">Name.</param>
/// <param name="TaxId">Tax id as typed.</param>
/// <param name="Code">Code.</param>
/// <param name="Email">E-mail address.</param>
/// <param name="Phone">Phone number in E.164.</param>
/// <param name="PaymentTermsDays">Payment terms in days.</param>
/// <param name="Notes">Free-text notes.</param>
/// <param name="Status">ACTIVE or INACTIVE.</param>
/// <param name="CreatedAt">Instant it was created.</param>
/// <param name="UpdatedAt">Instant it was last changed.</param>
/// <param name="Version">Optimistic-concurrency version.</param>
public sealed record SupplierDto(
    Guid Id,
    string Name,
    string? TaxId,
    string? Code,
    string? Email,
    string? Phone,
    int PaymentTermsDays,
    string? Notes,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    int Version) : IVersioned
{
    /// <summary>Builds the DTO of a supplier.</summary>
    /// <param name="supplier">The supplier.</param>
    /// <returns>The DTO.</returns>
    public static SupplierDto From(Supplier supplier) =>
        new(
            supplier.Id,
            supplier.Name,
            supplier.TaxId,
            supplier.Code,
            supplier.Email,
            supplier.PhoneE164,
            supplier.PaymentTermsDays,
            supplier.Notes,
            supplier.Status.ToString().ToUpperInvariant(),
            supplier.CreatedAt,
            supplier.UpdatedAt,
            supplier.Version);
}
