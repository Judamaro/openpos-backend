// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Results;

namespace OpenPos.SharedKernel.ValueObjects;

/// <summary>Email address, trimmed and lower-cased.</summary>
public readonly record struct Email
{
    private Email(string value) => Value = value;

    public string Value { get; }

    public static Result<Email> Create(string? input)
    {
        var value = input?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(value) || value.Length > 254 || value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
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
        if (labels.Length < 2 || labels.Any(l => l.Length == 0 || l.StartsWith('-') || l.EndsWith('-')))
        {
            return Invalid();
        }

        return new Email(value);
    }

    public override string ToString() => Value ?? string.Empty;

    private static Error Invalid() => Error.Validation("email", "must be a valid email address", "invalid_email");
}
