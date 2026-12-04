// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>Catalog of the expected errors of modifier groups (CAT-05).</summary>
public static class ModifierErrors
{
    /// <summary>The modifier group does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("Modifier group not found");

    /// <summary>An archived group cannot be assigned to a product.</summary>
    /// <param name="name">The group.</param>
    /// <returns>MODIFIER_GROUP_INACTIVE.</returns>
    public static Error GroupInactive(string name) =>
        Error.From(ErrorCodes.ModifierGroupInactive, detail: $"The modifier group {name} is archived and cannot be assigned");

    /// <summary>The variant an option consumes does not exist, does not track stock or belongs to a product with modifiers.</summary>
    /// <param name="field">The offending field.</param>
    /// <param name="reason">Why it is invalid.</param>
    /// <returns>MODIFIER_CONSUMPTION_INVALID.</returns>
    public static Error ConsumptionInvalid(string field, string reason) =>
        Error.From(ErrorCodes.ModifierConsumptionInvalid, detail: reason, errors: [new FieldError(field, "invalid_consumption", reason)]);

    /// <summary>A product cannot have a variant consumed by a modifier option and modifier groups at the same time.</summary>
    /// <returns>MODIFIER_CONSUMPTION_INVALID.</returns>
    public static Error ProductIsConsumed() =>
        Error.From(ErrorCodes.ModifierConsumptionInvalid, detail: "A variant of the product is consumed by a modifier option, so the product cannot have modifier groups");

    /// <summary>A group id is listed twice or does not exist in <c>PUT /products/{id}/modifier-groups</c>.</summary>
    /// <param name="index">The position in the list.</param>
    /// <param name="message">What is wrong.</param>
    /// <param name="code">The field error code.</param>
    /// <returns>VALIDATION_FAILED on <c>group_ids[index]</c>.</returns>
    public static Error InvalidGroupId(int index, string message, string code) => Error.Validation($"group_ids[{index}]", message, code);

    /// <summary>A product has too many groups.</summary>
    /// <returns>VALIDATION_FAILED on <c>group_ids</c>.</returns>
    public static Error TooManyGroups() => Error.Validation("group_ids", $"a product has at most {ModifierGroup.MaxGroupsPerProduct} modifier groups", "too_many");
}
