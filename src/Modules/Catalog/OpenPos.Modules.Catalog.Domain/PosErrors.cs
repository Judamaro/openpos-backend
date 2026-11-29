// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>Catalog of the expected errors of the POS catalog reads (CAT-04; the codes are those of Annex C of the spec).</summary>
public static class PosErrors
{
    /// <summary>The lookup has no code.</summary>
    /// <returns>VALIDATION_FAILED on <c>code</c>.</returns>
    public static Error CodeRequired() => Error.Validation("code", "is required");

    /// <summary>The code is the barcode of one item and the SKU of another.</summary>
    /// <param name="code">The scanned or typed code.</param>
    /// <returns>CODE_AMBIGUOUS.</returns>
    public static Error CodeAmbiguous(string code) =>
        Error.From(ErrorCodes.CodeAmbiguous, detail: $"The code {code} is a barcode of one item and the SKU of another");

    /// <summary>No active item matches the code.</summary>
    /// <param name="code">The scanned or typed code.</param>
    /// <returns>CODE_NOT_FOUND.</returns>
    public static Error CodeNotFound(string code) => Error.From(ErrorCodes.CodeNotFound, detail: $"No active item matches {code}");

    /// <summary>The snapshot cursor cannot be decoded.</summary>
    /// <returns>VALIDATION_FAILED on <c>since</c>.</returns>
    public static Error InvalidCursor() => Error.Validation("since", "is not a valid cursor", "invalid_cursor");
}
