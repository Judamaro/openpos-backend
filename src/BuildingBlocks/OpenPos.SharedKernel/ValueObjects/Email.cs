// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.ValueObjects;

/// <summary>Email address, trimmed and lower-cased.</summary>
public readonly record struct Email
{
    private Email(string value) => Value = value;

    /// <summary>Gets the normalized address.</summary>
    public string Value { get; }

    /// <summary>Validates and normalizes (trim, lower-case) an email address.</summary>
    /// <param name="input">Raw address.</param>
    /// <returns>The address, or a validation error.</returns>
    public static Result<Email> Create(string? input)
    {
        var value = input?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(value) || value.Length > 254 || value.Any(character => char.IsWhiteSpace(character) || char.IsControl(character)))
        {
            return Invalid();
        }

        var at = value.IndexOf('@', StringComparison.Ordinal);
        if (at <= 0 || at != value.LastIndexOf('@') || at > 64)
        {
            return Invalid();
        }

        var domain = value[(at + 1)..];
        var labels = domain.Split('.');
        if (labels.Length < 2 || labels.Any(label => label.Length == 0 || label.StartsWith('-') || label.EndsWith('-')))
        {
            return Invalid();
        }

        return new Email(value);
    }

    /// <inheritdoc />
    public override string ToString() => Value ?? string.Empty;

    private static Error Invalid() => Error.Validation("email", "must be a valid email address", "invalid_email");
}
