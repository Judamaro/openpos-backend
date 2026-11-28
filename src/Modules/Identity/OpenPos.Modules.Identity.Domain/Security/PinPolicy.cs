// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain.Security;

/// <summary>PIN rules of CFG-03 RN-2: 4 to 6 digits and not trivial. (Uniqueness within a branch needs the hashes and lives in the application layer.)</summary>
public static class PinPolicy
{
    /// <summary>The fewest digits of a PIN.</summary>
    public const int MinLength = 4;
    /// <summary>The most digits of a PIN.</summary>
    public const int MaxLength = 6;

    /// <summary>Common PINs that are not caught by the structural rules (keypad patterns, years, popular choices).</summary>
    private static readonly HashSet<string> Blacklist = new(StringComparer.Ordinal)
    {
        "2580", "0852", "1357", "2468", "1379", "1004", "2000", "2001", "1122", "6969", "4200", "1313", "1212", "2020", "2021", "2022",
        "2023", "2024", "2025", "2026", "1990", "1234", "4321", "1010", "0101", "7777", "5683", "0007", "1111", "9999", "8520",
        "12345", "54321", "13579", "24680", "11223", "12321", "11111", "00000", "99999", "98765", "112233", "123123", "121212",
        "123456", "654321", "000000", "111111", "999999", "123321", "159753", "147258", "258369", "010101", "696969", "112211",
        "102030", "135790", "654123", "789456", "456789", "987654", "321654", "123654", "159357", "202020", "101010", "111222",
    };

    /// <summary>Validates the shape of a PIN and rejects trivial ones.</summary>
    /// <param name="pin">The candidate PIN.</param>
    /// <returns>Success, or a validation error on <c>pin</c>.</returns>
    public static Result Validate(string? pin)
    {
        if (pin is null || pin.Length is < MinLength or > MaxLength || !pin.All(char.IsAsciiDigit))
        {
            return PasswordErrors.InvalidPin();
        }

        return IsTrivial(pin) ? PasswordErrors.TrivialPin() : Result.Success();
    }

    /// <summary>Tells whether a PIN is trivial: blacklisted, repeated digits, a straight run or a repeated block.</summary>
    /// <param name="pin">The PIN.</param>
    /// <returns>True when the PIN is too easy to guess.</returns>
    public static bool IsTrivial(string pin)
    {
        if (Blacklist.Contains(pin) || pin.All(digit => digit == pin[0]))
        {
            return true;
        }

        // Straight runs: 1234, 4321, 2345, 7890, 0987 ...
        if (IsRun(pin, 1) || IsRun(pin, -1))
        {
            return true;
        }

        // A short block repeated: 1212, 123123, 4545 ...
        for (var size = 1; size <= pin.Length / 2; size++)
        {
            if (pin.Length % size == 0 && Enumerable.Range(0, pin.Length).All(index => pin[index] == pin[index % size]))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsRun(string pin, int step)
    {
        for (var i = 1; i < pin.Length; i++)
        {
            var expected = (pin[i - 1] - '0' + step + 10) % 10;
            if (pin[i] - '0' != expected)
            {
                return false;
            }
        }

        return true;
    }
}
