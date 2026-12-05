// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Domain;

/// <summary>A registry the administrator trusts: the URL of a JSON index of plugins and the ECDSA P-256 public keys that sign them (API-03 RN-1).</summary>
public sealed class PluginRegistrySource : AggregateRoot<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private PluginRegistrySource()
    {
    }

    /// <summary>Gets the display name.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the URL of the index.</summary>
    public string Url { get; private set; } = string.Empty;

    /// <summary>Gets the trusted public keys (PEM).</summary>
    public string[] TrustedKeys { get; private set; } = [];

    /// <summary>Gets a value indicating whether the source is used.</summary>
    public bool Enabled { get; private set; }

    /// <summary>Creates a source after validating its name and keys (the URL is checked by the caller against the outbound rules).</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="name">Display name, up to 100 characters.</param>
    /// <param name="url">URL of the index.</param>
    /// <param name="trustedKeys">The public keys in PEM (1 to 10, ECDSA P-256).</param>
    /// <param name="enabled">Whether the source starts enabled.</param>
    /// <returns>The source, or VALIDATION_FAILED.</returns>
    public static Result<PluginRegistrySource> Create(Guid id, string? name, string? url, IReadOnlyList<string>? trustedKeys, bool enabled)
    {
        var errors = new List<FieldError>();
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100)
        {
            errors.Add(new FieldError("name", "invalid", "is required and at most 100 characters"));
        }

        if (string.IsNullOrWhiteSpace(url) || url.Trim().Length > WebhookLimits.MaxUrl)
        {
            errors.Add(new FieldError("url", "invalid", $"is required and at most {WebhookLimits.MaxUrl} characters"));
        }

        var keys = (trustedKeys ?? []).Select(key => key?.Trim() ?? string.Empty).Where(key => key.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
        if (keys.Length is 0 or > PluginLimits.MaxTrustedKeys)
        {
            errors.Add(new FieldError("trusted_keys", "invalid", $"must have between 1 and {PluginLimits.MaxTrustedKeys} public keys in PEM"));
        }
        else if (keys.Any(key => !PluginSignature.IsValidPublicKey(key)))
        {
            errors.Add(new FieldError("trusted_keys", "invalid", "every key must be an ECDSA P-256 public key in PEM"));
        }

        return errors.Count > 0
            ? Error.Validation(errors)
            : new PluginRegistrySource { Id = id, Name = name!.Trim(), Url = url!.Trim(), TrustedKeys = keys, Enabled = enabled };
    }
}
