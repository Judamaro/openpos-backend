// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.ValueObjects;

/// <summary>Stock keeping unit. Trimmed, 1..64 characters, compared case-insensitively.</summary>
public readonly record struct Sku
{
    /// <summary>Maximum length of a SKU.</summary>
    public const int MaxLength = 64;

    private readonly string? _value;

    private Sku(string value) => _value = value;

    /// <summary>Gets the trimmed SKU; empty for a default instance.</summary>
    public string Value => _value ?? string.Empty;

    /// <summary>Validates and trims a SKU.</summary>
    /// <param name="value">Raw SKU.</param>
    /// <returns>The SKU, or a validation error.</returns>
    public static Result<Sku> Create(string? value)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > MaxLength || trimmed.Any(char.IsControl))
        {
            return Error.Validation("sku", $"must be 1 to {MaxLength} printable characters", "invalid_sku");
        }

        return new Sku(trimmed);
    }

    /// <summary>Compares two SKUs ignoring case.</summary>
    /// <param name="other">SKU to compare with.</param>
    /// <returns>True when equal ignoring case.</returns>
    public bool Equals(Sku other) => string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Value);

    /// <inheritdoc />
    public override string ToString() => Value;
}
