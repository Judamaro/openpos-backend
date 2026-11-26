// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Results;

namespace OpenPos.SharedKernel.ValueObjects;

/// <summary>Stock keeping unit. Trimmed, 1..64 characters, compared case-insensitively.</summary>
public readonly record struct Sku
{
    public const int MaxLength = 64;

    private readonly string? _value;

    private Sku(string value) => _value = value;

    public string Value => _value ?? string.Empty;

    public static Result<Sku> Create(string? value)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > MaxLength || trimmed.Any(char.IsControl))
        {
            return Error.Validation("sku", $"must be 1 to {MaxLength} printable characters", "invalid_sku");
        }

        return new Sku(trimmed);
    }

    public bool Equals(Sku other) => string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);

    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Value);

    public override string ToString() => Value;
}
