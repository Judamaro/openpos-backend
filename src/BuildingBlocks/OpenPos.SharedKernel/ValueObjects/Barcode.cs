// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Results;

namespace OpenPos.SharedKernel.ValueObjects;

public enum BarcodeSymbology
{
    Ean13,
    Ean8,
    UpcA,
    Code128,
    Internal,
}

/// <summary>Barcode with check-digit validation for EAN-13, EAN-8 and UPC-A (spec CAT-01 RN-2).</summary>
public readonly record struct Barcode(string Value, BarcodeSymbology Symbology)
{
    /// <summary>Creates a barcode. When <paramref name="symbology"/> is omitted it is inferred from length and content.</summary>
    public static Result<Barcode> Create(string? value, BarcodeSymbology? symbology = null)
    {
        var code = value?.Trim();
        if (string.IsNullOrEmpty(code) || code.Length > 80 || code.Any(c => c is < ' ' or > '~'))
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

    public static bool IsValidEan13(string code) => code.Length == 13 && HasValidCheckDigit(code, oddWeightFromRight: 3);

    public static bool IsValidEan8(string code) => code.Length == 8 && HasValidCheckDigit(code, oddWeightFromRight: 3);

    public static bool IsValidUpcA(string code) => code.Length == 12 && HasValidCheckDigit(code, oddWeightFromRight: 3);

    private static BarcodeSymbology Infer(string code)
    {
        if (code.All(char.IsAsciiDigit))
        {
            switch (code.Length)
            {
                case 13: return BarcodeSymbology.Ean13;
                case 8: return BarcodeSymbology.Ean8;
                case 12: return BarcodeSymbology.UpcA;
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

    public override string ToString() => Value;
}
