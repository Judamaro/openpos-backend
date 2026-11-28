// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>Catalog of the expected errors of the payment method aggregate (the codes are those of Annex C of the spec).</summary>
public static class PaymentMethodErrors
{
    /// <summary>The code does not match the lowercase pattern.</summary>
    /// <returns>VALIDATION_FAILED on <c>code</c>.</returns>
    public static Error InvalidCode() => Error.Validation("code", "must have 2 to 40 lowercase letters, digits, '-' or '_'", "invalid_code");

    /// <summary>The name is missing or longer than 80 characters.</summary>
    /// <returns>VALIDATION_FAILED on <c>name</c>.</returns>
    public static Error NameRequired() => Error.Validation("name", "is required (80 characters at most)", "required");

    /// <summary>The branch list is empty: <c>null</c> means every branch.</summary>
    /// <returns>VALIDATION_FAILED on <c>branch_ids</c>.</returns>
    public static Error BranchIdsInvalid() => Error.Validation("branch_ids", "send null for every branch or at least one branch id", "invalid");

    /// <summary>The payment method does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("Payment method not found");

    /// <summary>Another payment method already uses the code.</summary>
    /// <param name="code">The code.</param>
    /// <returns>CODE_TAKEN.</returns>
    public static Error CodeTaken(string code) => Error.From(ErrorCodes.CodeTaken, detail: $"The code '{code}' is already used by another payment method");

    /// <summary>A unique index rejected a concurrent write of the code.</summary>
    /// <returns>CODE_TAKEN.</returns>
    public static Error CodeTakenOnWrite() => Error.From(ErrorCodes.CodeTaken, detail: "The code is already used by another payment method");

    /// <summary>The requested payment method id is already taken.</summary>
    /// <returns>VALIDATION_FAILED on <c>id</c>.</returns>
    public static Error IdTaken() => Error.Validation("id", "is already in use", "id_taken");

    /// <summary>At least one active CASH payment method must remain.</summary>
    /// <returns>INVALID_STATE.</returns>
    public static Error LastCashMethod() => Error.From(ErrorCodes.InvalidState, detail: "At least one active CASH payment method must remain");

    /// <summary>The method has recorded payments and can only be deactivated.</summary>
    /// <returns>INVALID_STATE.</returns>
    public static Error InUse() => Error.From(ErrorCodes.InvalidState, detail: "The method has recorded payments: deactivate it instead of deleting it");
}
