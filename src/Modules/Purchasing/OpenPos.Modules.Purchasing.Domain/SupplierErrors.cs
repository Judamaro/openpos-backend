// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Domain;

/// <summary>Catalog of the expected errors of the supplier aggregate and of the supplier products (the codes are those of Annex C of the spec).</summary>
public static class SupplierErrors
{
    /// <summary>The supplier does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("Supplier not found");

    /// <summary>The name is missing or longer than 200 characters.</summary>
    /// <returns>VALIDATION_FAILED on <c>name</c>.</returns>
    public static Error NameInvalid() => Error.Validation("name", "is required (200 characters at most)", "required");

    /// <summary>A text field exceeds its maximum length.</summary>
    /// <param name="field">Wire name of the field.</param>
    /// <param name="max">The maximum length.</param>
    /// <returns>VALIDATION_FAILED on the field.</returns>
    public static Error TooLong(string field, int max) => Error.Validation(field, $"must have at most {max} characters", "too_long");

    /// <summary>The payment terms are outside 0 to 365 days.</summary>
    /// <returns>VALIDATION_FAILED on <c>payment_terms_days</c>.</returns>
    public static Error PaymentTermsInvalid() => Error.Validation("payment_terms_days", "must be between 0 and 365", "out_of_range");

    /// <summary>The status is neither ACTIVE nor INACTIVE.</summary>
    /// <returns>VALIDATION_FAILED on <c>status</c>.</returns>
    public static Error StatusInvalid() => Error.Validation("status", "must be ACTIVE or INACTIVE", "invalid");

    /// <summary>Another supplier has the same tax id or code.</summary>
    /// <param name="field">The duplicated field (<c>tax_id</c> or <c>code</c>).</param>
    /// <returns>SUPPLIER_DUPLICATE.</returns>
    public static Error Duplicate(string field) => Error.From(ErrorCodes.SupplierDuplicate, detail: $"another supplier already has this {field}");

    /// <summary>The supplier has purchase orders or goods receipts, so it can only be deactivated.</summary>
    /// <returns>SUPPLIER_IN_USE.</returns>
    public static Error InUse() => Error.From(ErrorCodes.SupplierInUse, detail: "The supplier has purchase orders or goods receipts; deactivate it instead");

    /// <summary>The supplier is inactive and takes no new documents.</summary>
    /// <returns>SUPPLIER_INACTIVE.</returns>
    public static Error Inactive() => Error.From(ErrorCodes.SupplierInactive, detail: "The supplier is inactive");

    /// <summary>The supplier SKU is longer than 40 characters.</summary>
    /// <param name="index">Zero-based index of the item.</param>
    /// <returns>VALIDATION_FAILED on <c>items[index].supplier_sku</c>.</returns>
    public static Error SupplierSkuTooLong(int index) => Error.Validation($"items[{index}].supplier_sku", "must have at most 40 characters", "too_long");

    /// <summary>An item has no variant.</summary>
    /// <param name="index">Zero-based index of the item.</param>
    /// <returns>VALIDATION_FAILED on <c>items[index].variant_id</c>.</returns>
    public static Error VariantRequired(int index) => Error.Validation($"items[{index}].variant_id", "is required", "required");

    /// <summary>The same variant appears twice in the request.</summary>
    /// <param name="index">Zero-based index of the repeated item.</param>
    /// <returns>VALIDATION_FAILED on <c>items[index].variant_id</c>.</returns>
    public static Error VariantRepeated(int index) => Error.Validation($"items[{index}].variant_id", "is repeated", "duplicate");

    /// <summary>The variant does not exist or was deleted.</summary>
    /// <param name="index">Zero-based index of the item.</param>
    /// <returns>VALIDATION_FAILED on <c>items[index].variant_id</c>.</returns>
    public static Error UnknownVariant(int index) => Error.Validation($"items[{index}].variant_id", "unknown variant", "unknown_variant");

    /// <summary>A race made two suppliers preferred for the same variant.</summary>
    /// <returns>VALIDATION_FAILED on <c>items</c>.</returns>
    public static Error PreferredConflict() => Error.Validation("items", "another request changed the preferred supplier of the variant; retry", "conflict");
}
