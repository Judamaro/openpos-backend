// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.ValueObjects;

/// <summary>Symbology of a barcode; the first three have a GS1 check digit.</summary>
public enum BarcodeSymbology
{
    /// <summary>EAN-13, thirteen digits.</summary>
    Ean13,

    /// <summary>EAN-8, eight digits.</summary>
    Ean8,

    /// <summary>UPC-A, twelve digits.</summary>
    UpcA,

    /// <summary>Code 128, free printable ASCII text.</summary>
    Code128,

    /// <summary>Store-generated internal code, not checksum-validated.</summary>
    Internal,
}

/// <summary>Barcode with check-digit validation for EAN-13, EAN-8 and UPC-A (spec CAT-01 RN-2).</summary>
/// <param name="Value">Barcode text.</param>
/// <param name="Symbology">Symbology the value was validated against.</param>
public readonly record struct Barcode(string Value, BarcodeSymbology Symbology)
{
    /// <summary>Creates a barcode. When <paramref name="symbology"/> is omitted it is inferred from length and content.</summary>
    /// <param name="value">Raw barcode text.</param>
    /// <param name="symbology">Explicit symbology, or null to infer it.</param>
    /// <returns>The barcode, or a validation / <see cref="ErrorCodes.BarcodeChecksumInvalid"/> error.</returns>
    public static Result<Barcode> Create(string? value, BarcodeSymbology? symbology = null)
    {
        var code = value?.Trim();
        if (string.IsNullOrEmpty(code) || code.Length > 80 || code.Any(character => character is < ' ' or > '~'))
        {
            return Error.Validation("barcode", "must be 1 to 80 printable ASCII characters", "invalid_barcode");
        }

        var resolved = symbology ?? Infer(code);
        var valid = resolved switch
        {
            BarcodeSymbology.Ean13 => IsValidEan13(code),
            BarcodeSymbology.Ean8 => IsValidEan8(code),
            BarcodeSymbology.UpcA => IsValidUpcA(code),
            _ => true,
        };

        return valid
            ? new Barcode(code, resolved)
            : Error.From(ErrorCodes.BarcodeChecksumInvalid, detail: $"{resolved} check digit is invalid");
    }

    /// <summary>Checks the EAN-13 length and check digit.</summary>
    /// <param name="code">Candidate code.</param>
    /// <returns>True when valid.</returns>
    public static bool IsValidEan13(string code) => code.Length == 13 && HasValidCheckDigit(code, oddWeightFromRight: 3);

    /// <summary>Checks the EAN-8 length and check digit.</summary>
    /// <param name="code">Candidate code.</param>
    /// <returns>True when valid.</returns>
    public static bool IsValidEan8(string code) => code.Length == 8 && HasValidCheckDigit(code, oddWeightFromRight: 3);

    /// <summary>Checks the UPC-A length and check digit.</summary>
    /// <param name="code">Candidate code.</param>
    /// <returns>True when valid.</returns>
    public static bool IsValidUpcA(string code) => code.Length == 12 && HasValidCheckDigit(code, oddWeightFromRight: 3);

    private static BarcodeSymbology Infer(string code)
    {
        if (code.All(char.IsAsciiDigit))
        {
            switch (code.Length)
            {
                case 13:
                    return BarcodeSymbology.Ean13;
                case 8:
                    return BarcodeSymbology.Ean8;
                case 12:
                    return BarcodeSymbology.UpcA;
            }
        }

        return BarcodeSymbology.Code128;
    }

    /// <summary>
    /// GS1 check digit: starting from the digit left of the check digit and moving left, weights alternate 3, 1, 3, 1...
    /// The sum including the check digit must be a multiple of 10.
    /// </summary>
    private static bool HasValidCheckDigit(string code, int oddWeightFromRight)
    {
        if (!code.All(char.IsAsciiDigit))
        {
            return false;
        }

        var sum = 0;
        var weight = oddWeightFromRight;
        for (var i = code.Length - 2; i >= 0; i--)
        {
            sum += (code[i] - '0') * weight;
            weight = weight == 3 ? 1 : 3;
        }

        var check = (10 - (sum % 10)) % 10;
        return check == code[^1] - '0';
    }

    /// <inheritdoc />
    public override string ToString() => Value;
}
