// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Application.Suppliers;

/// <summary>POST /suppliers.</summary>
/// <param name="Name">Name (1 to 200 characters).</param>
/// <param name="TaxId">Tax id.</param>
/// <param name="Code">Code.</param>
/// <param name="Email">E-mail address.</param>
/// <param name="Phone">Phone number.</param>
/// <param name="PaymentTermsDays">Payment terms in days (0 to 365).</param>
/// <param name="Notes">Free-text notes.</param>
public sealed record CreateSupplierCommand(string? Name, string? TaxId, string? Code, string? Email, string? Phone, int? PaymentTermsDays, string? Notes) : ICommand<SupplierDto>;

/// <summary>PATCH /suppliers/{id}: a null field stays, an empty optional text clears it.</summary>
/// <param name="Id">Identifier of the supplier.</param>
/// <param name="ExpectedVersion">Version from <c>If-Match</c>.</param>
/// <param name="Patch">The requested changes.</param>
public sealed record UpdateSupplierCommand(Guid Id, int ExpectedVersion, SupplierPatch Patch) : ICommand<SupplierDto>;

/// <summary>DELETE /suppliers/{id}: only a supplier without documents can be deleted.</summary>
/// <param name="Id">Identifier of the supplier.</param>
public sealed record DeleteSupplierCommand(Guid Id) : ICommand;

/// <summary>One item of PUT /suppliers/{id}/products.</summary>
/// <param name="VariantId">The variant.</param>
/// <param name="SupplierSku">The supplier's SKU (null keeps it, empty clears it).</param>
/// <param name="IsPreferred">Whether the supplier becomes the preferred one (null keeps it, false for a new relation).</param>
public sealed record SupplierProductInput(Guid VariantId, string? SupplierSku, bool? IsPreferred);

/// <summary>PUT /suppliers/{id}/products: upserts the items; with <paramref name="Replace"/> the relations not listed are removed.</summary>
/// <param name="SupplierId">Identifier of the supplier.</param>
/// <param name="Items">The relations to create or update.</param>
/// <param name="Replace">Whether the relations that are not listed are deleted.</param>
public sealed record UpsertSupplierProductsCommand(Guid SupplierId, IReadOnlyList<SupplierProductInput>? Items, bool Replace) : ICommand<IReadOnlyList<SupplierProductDto>>;

/// <summary>GET /suppliers/{id}.</summary>
/// <param name="Id">Identifier of the supplier.</param>
public sealed record GetSupplierQuery(Guid Id) : IQuery<SupplierDto>;

/// <summary>GET /suppliers.</summary>
/// <param name="Q">Text searched in the name, tax id and code.</param>
/// <param name="Status">Optional status filter (ACTIVE or INACTIVE).</param>
/// <param name="Limit">Requested page size.</param>
/// <param name="Cursor">Opaque cursor of the previous page.</param>
/// <param name="Sort">The <c>sort</c> query value, or null for the default order.</param>
public sealed record ListSuppliersQuery(string? Q, string? Status, int? Limit, string? Cursor, string? Sort) : IQuery<CursorPage<SupplierDto>>;

/// <summary>GET /suppliers/{id}/products.</summary>
/// <param name="SupplierId">Identifier of the supplier.</param>
/// <param name="Limit">Requested page size.</param>
/// <param name="Cursor">Opaque cursor of the previous page.</param>
/// <param name="Sort">The <c>sort</c> query value, or null for the default order.</param>
public sealed record ListSupplierProductsQuery(Guid SupplierId, int? Limit, string? Cursor, string? Sort) : IQuery<CursorPage<SupplierProductDto>>;
