// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>Catalog of the expected errors of the physical count aggregate (the codes are those of Annex C of the spec).</summary>
public static class StockCountErrors
{
    /// <summary>The count does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("Stock count not found");

    /// <summary>The branch already has a count that is OPEN or SUBMITTED.</summary>
    /// <returns>COUNT_ALREADY_OPEN.</returns>
    public static Error AlreadyOpen() => Error.From(ErrorCodes.CountAlreadyOpen, detail: "The branch already has a physical count in progress");

    /// <summary>The status of the count does not allow the action.</summary>
    /// <param name="action">What was attempted (<c>submit</c>, <c>post</c>...).</param>
    /// <param name="status">The current status.</param>
    /// <returns>COUNT_NOT_EDITABLE.</returns>
    public static Error NotEditable(string action, CountStatus status) =>
        Error.From(ErrorCodes.CountNotEditable, detail: $"cannot {action} a count that is {status.ToString().ToUpperInvariant()}");

    /// <summary>The count is worth more than the approval threshold and the caller cannot approve it.</summary>
    /// <param name="total">Σ |difference| × avg_cost.</param>
    /// <param name="threshold">Approval threshold in force.</param>
    /// <returns>COUNT_APPROVAL_REQUIRED with the <c>value</c> and <c>threshold</c> extensions.</returns>
    public static Error ApprovalRequired(decimal total, decimal threshold) =>
        Error.From(ErrorCodes.CountApprovalRequired, detail: $"The count differences are worth {total:0.####}, above the approval threshold of {threshold:0.####}")
            .WithExtension("value", total.ToString("F4", System.Globalization.CultureInfo.InvariantCulture))
            .WithExtension("threshold", threshold.ToString("F4", System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>A partial count needs at least one variant.</summary>
    /// <returns>VALIDATION_FAILED on <c>variant_ids</c>.</returns>
    public static Error PartialNeedsVariants() => Error.Validation("variant_ids", "a PARTIAL count needs at least one variant", "required");

    /// <summary>The scope is not FULL or PARTIAL.</summary>
    /// <returns>VALIDATION_FAILED on <c>scope</c>.</returns>
    public static Error InvalidScope() => Error.Validation("scope", "must be FULL or PARTIAL", "invalid_scope");

    /// <summary>Too many variants were named when creating a partial count.</summary>
    /// <param name="max">The maximum.</param>
    /// <returns>VALIDATION_FAILED on <c>variant_ids</c>.</returns>
    public static Error TooManyVariants(int max) => Error.Validation("variant_ids", $"at most {max} variants are accepted", "too_many");

    /// <summary>The recorded quantity breaks the counting rules.</summary>
    /// <param name="detail">What is wrong.</param>
    /// <returns>INVALID_QUANTITY.</returns>
    public static Error InvalidQuantity(string detail) => Error.From(ErrorCodes.InvalidQuantity, detail: detail);

    /// <summary>The request carries no items or too many.</summary>
    /// <param name="max">The maximum number of items.</param>
    /// <returns>VALIDATION_FAILED on <c>items</c>.</returns>
    public static Error ItemsOutOfRange(int max) => Error.Validation("items", $"between 1 and {max} items are required", "out_of_range");

    /// <summary>An item names both or none of <c>variant_id</c> and <c>code</c>.</summary>
    /// <param name="index">Zero-based index of the item.</param>
    /// <returns>VALIDATION_FAILED on <c>items[index]</c>.</returns>
    public static Error ItemNeedsVariantOrCode(int index) =>
        Error.Validation($"items[{index}]", "exactly one of variant_id or code is required", "required");

    /// <summary>The counting mode is not SET or ADD.</summary>
    /// <returns>VALIDATION_FAILED on <c>mode</c>.</returns>
    public static Error InvalidMode() => Error.Validation("mode", "must be SET or ADD", "invalid_mode");

    /// <summary>The uncounted policy is not IGNORE or ZERO.</summary>
    /// <returns>VALIDATION_FAILED on <c>uncounted</c>.</returns>
    public static Error InvalidUncountedPolicy() => Error.Validation("uncounted", "must be IGNORE or ZERO", "invalid_uncounted");

    /// <summary>The differences cannot be listed while the count is blind.</summary>
    /// <returns>VALIDATION_FAILED on <c>filter[difference]</c>.</returns>
    public static Error BlindCount() =>
        Error.Validation("filter[difference]", "not available while the count is OPEN for callers that cannot approve counts", "blind_count");
}
