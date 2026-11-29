// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>Catalog of the expected errors of the category aggregate and its tree (the codes are those of Annex C of the spec).</summary>
public static class CategoryErrors
{
    /// <summary>The category does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("Category not found");

    /// <summary>The category name is empty or longer than 100 characters.</summary>
    /// <returns>VALIDATION_FAILED on <c>name</c>.</returns>
    public static Error InvalidName() => Error.Validation("name", "must be 1 to 100 characters");

    /// <summary>The code prefix has no letters or digits once normalized.</summary>
    /// <returns>VALIDATION_FAILED on <c>code_prefix</c>.</returns>
    public static Error InvalidCodePrefix() => Error.Validation("code_prefix", "must contain 1 to 8 letters or digits");

    /// <summary>The color is longer than 20 characters.</summary>
    /// <returns>VALIDATION_FAILED on <c>color</c>.</returns>
    public static Error ColorTooLong() => Error.Validation("color", "must be at most 20 characters");

    /// <summary>The parent category does not exist.</summary>
    /// <returns>VALIDATION_FAILED on <c>parent_id</c>.</returns>
    public static Error UnknownParent() => Error.Validation("parent_id", "the parent category does not exist", "unknown_parent");

    /// <summary>A category cannot be moved under itself or one of its descendants.</summary>
    /// <returns>VALIDATION_FAILED on <c>parent_id</c>.</returns>
    public static Error Cycle() => Error.Validation("parent_id", "a category cannot be moved under itself or its descendants", "category_cycle");

    /// <summary>The category tree would exceed its maximum depth.</summary>
    /// <param name="maxDepth">The maximum number of levels.</param>
    /// <returns>CATEGORY_DEPTH_EXCEEDED.</returns>
    public static Error DepthExceeded(int maxDepth) =>
        Error.From(ErrorCodes.CategoryDepthExceeded, detail: $"Categories can have at most {maxDepth} levels");

    /// <summary>The category still has subcategories or active products.</summary>
    /// <returns>CATEGORY_NOT_EMPTY.</returns>
    public static Error NotEmpty() => Error.From(ErrorCodes.CategoryNotEmpty, detail: "The category has subcategories or active products");

    /// <summary>The referenced category does not exist.</summary>
    /// <returns>VALIDATION_FAILED on <c>category_id</c>.</returns>
    public static Error Unknown() => Error.Validation("category_id", "the category does not exist", "unknown_category");
}
