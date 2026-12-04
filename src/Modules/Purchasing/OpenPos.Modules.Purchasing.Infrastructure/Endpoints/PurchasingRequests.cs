// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Infrastructure.Endpoints;

/// <summary>Body of POST /suppliers.</summary>
/// <param name="Name">Name (1 to 200 characters).</param>
/// <param name="TaxId">Tax id (up to 30 characters, unique ignoring spaces and dots).</param>
/// <param name="Code">Code (up to 20 characters, unique).</param>
/// <param name="Email">E-mail address.</param>
/// <param name="Phone">Phone number.</param>
/// <param name="PaymentTermsDays">Payment terms in days (0 to 365).</param>
/// <param name="Notes">Free-text notes.</param>
public sealed record CreateSupplierRequest(string? Name, string? TaxId, string? Code, string? Email, string? Phone, int? PaymentTermsDays, string? Notes);

/// <summary>Body of PATCH /suppliers/{id}: a field that is not sent stays; an empty optional text clears it.</summary>
/// <param name="Name">New name.</param>
/// <param name="TaxId">New tax id.</param>
/// <param name="Code">New code.</param>
/// <param name="Email">New e-mail address.</param>
/// <param name="Phone">New phone number.</param>
/// <param name="PaymentTermsDays">New payment terms in days.</param>
/// <param name="Notes">New notes.</param>
/// <param name="Status">ACTIVE or INACTIVE.</param>
public sealed record UpdateSupplierRequest(string? Name, string? TaxId, string? Code, string? Email, string? Phone, int? PaymentTermsDays, string? Notes, string? Status);

/// <summary>One item of the body of PUT /suppliers/{id}/products.</summary>
/// <param name="VariantId">The variant.</param>
/// <param name="SupplierSku">The supplier's SKU.</param>
/// <param name="IsPreferred">Whether the supplier is the preferred one for the variant.</param>
public sealed record SupplierProductRequest(Guid VariantId, string? SupplierSku, bool? IsPreferred);

/// <summary>Body of PUT /suppliers/{id}/products.</summary>
/// <param name="Items">The relations to create or update.</param>
/// <param name="Replace">Whether the relations that are not listed are deleted (default false: upsert).</param>
public sealed record UpsertSupplierProductsRequest(IReadOnlyList<SupplierProductRequest>? Items, bool? Replace);

/// <summary>One line of the body of POST /purchase-orders and PUT /purchase-orders/{id}/lines.</summary>
/// <param name="VariantId">Variant ordered.</param>
/// <param name="QuantityOrdered">Quantity ordered.</param>
/// <param name="UnitCost">Net unit cost; omitted proposes the last cost of the supplier, else the catalog cost.</param>
public sealed record PurchaseLineRequest(Guid VariantId, [property: QuantityString] decimal QuantityOrdered, [property: MoneyString] decimal? UnitCost);

/// <summary>Body of POST /purchase-orders.</summary>
/// <param name="SupplierId">The supplier.</param>
/// <param name="BranchId">Destination branch; defaults to the branch of the token.</param>
/// <param name="ExpectedAt">Expected delivery date.</param>
/// <param name="Note">Free-text note.</param>
/// <param name="Lines">Lines of the order.</param>
public sealed record CreatePurchaseOrderRequest(Guid? SupplierId, Guid? BranchId, DateOnly? ExpectedAt, string? Note, IReadOnlyList<PurchaseLineRequest>? Lines);

/// <summary>Body of PATCH /purchase-orders/{id}.</summary>
/// <param name="SupplierId">New supplier.</param>
/// <param name="BranchId">New destination branch.</param>
/// <param name="ExpectedAt">New expected date.</param>
/// <param name="Note">New note (empty clears it).</param>
public sealed record UpdatePurchaseOrderRequest(Guid? SupplierId, Guid? BranchId, DateOnly? ExpectedAt, string? Note);

/// <summary>Body of PUT /purchase-orders/{id}/lines.</summary>
/// <param name="Lines">The new lines.</param>
public sealed record ReplacePurchaseLinesRequest(IReadOnlyList<PurchaseLineRequest>? Lines);

/// <summary>One line of the body of POST /goods-receipts and PUT /goods-receipts/{id}/lines.</summary>
/// <param name="PoLineId">The purchase order line received (receipts against an order).</param>
/// <param name="VariantId">The variant received (direct receipts).</param>
/// <param name="Quantity">Quantity received.</param>
/// <param name="UnitCost">Net unit cost; omitted uses the cost of the order line, or the supplier's last cost, else the catalog cost.</param>
public sealed record ReceiptLineRequest(Guid? PoLineId, Guid? VariantId, [property: QuantityString] decimal Quantity, [property: MoneyString] decimal? UnitCost);

/// <summary>Body of POST /goods-receipts.</summary>
/// <param name="PurchaseOrderId">The purchase order; omit for a direct receipt.</param>
/// <param name="SupplierId">The supplier of a direct receipt.</param>
/// <param name="BranchId">Branch of a direct receipt; defaults to the branch of the token.</param>
/// <param name="SupplierInvoiceNumber">Number of the supplier's invoice.</param>
/// <param name="ReceivedAt">Instant the goods arrived; defaults to now.</param>
/// <param name="Note">Free-text note.</param>
/// <param name="Lines">Lines; omitted on a receipt against an order, everything pending is received.</param>
public sealed record CreateGoodsReceiptRequest(
    Guid? PurchaseOrderId,
    Guid? SupplierId,
    Guid? BranchId,
    string? SupplierInvoiceNumber,
    DateTimeOffset? ReceivedAt,
    string? Note,
    IReadOnlyList<ReceiptLineRequest>? Lines);

/// <summary>Body of PUT /goods-receipts/{id}/lines.</summary>
/// <param name="Lines">The new lines.</param>
public sealed record ReplaceReceiptLinesRequest(IReadOnlyList<ReceiptLineRequest>? Lines);
