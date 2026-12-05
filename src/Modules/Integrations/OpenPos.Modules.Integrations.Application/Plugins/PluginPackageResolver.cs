// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Application.Plugins;

/// <summary>A plugin version whose manifest was downloaded and passed every check.</summary>
/// <param name="Manifest">The parsed manifest.</param>
/// <param name="ManifestJson">The manifest as downloaded (what is stored).</param>
/// <param name="Signature">The signature from the index.</param>
internal sealed record VerifiedPackage(PluginManifest Manifest, string ManifestJson, string Signature);

/// <summary>
/// The checks shared by install and upgrade (API-03 RN-2 and RN-5): the version exists in the source, the manifest verifies against a trusted key of
/// the source, it is the plugin and version that were asked for, the core is inside <c>core_compat</c>, the permissions are acceptable and the
/// administrator approved exactly those.
/// </summary>
/// <param name="registry">Reads the index and the manifest.</param>
/// <param name="catalog">The event catalog.</param>
/// <param name="urlValidator">Checks the manifest URL.</param>
internal sealed class PluginPackageResolver(IPluginRegistryClient registry, IIntegrationEventCatalog catalog, IWebhookUrlValidator urlValidator)
{
    /// <summary>Downloads and verifies a plugin version.</summary>
    /// <param name="source">The registry source.</param>
    /// <param name="id">The plugin id.</param>
    /// <param name="version">The version.</param>
    /// <param name="approvedPermissions">The permissions the administrator approved.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The verified package, or the first check that failed.</returns>
    public async Task<Result<VerifiedPackage>> ResolveAsync(PluginRegistrySource source, string id, string version, IReadOnlyList<string>? approvedPermissions, CancellationToken cancellationToken)
    {
        if (!SemanticVersion.TryParse(version, out var wanted))
        {
            return Error.Validation("version", "must be a SemVer 2.0 version", "invalid");
        }

        var index = await registry.GetIndexAsync(source, cancellationToken);
        if (index.IsFailure)
        {
            return index.Error;
        }

        var entry = index.Value.FirstOrDefault(plugin => plugin.Id == id)?.Versions
            .FirstOrDefault(candidate => SemanticVersion.TryParse(candidate.Version, out var parsed) && parsed.CompareTo(wanted) == 0);
        if (entry is null)
        {
            return PluginErrors.VersionNotFound(id, version);
        }

        var url = await urlValidator.ValidateAsync(entry.ManifestUrl, cancellationToken);
        if (url.IsFailure)
        {
            return PluginErrors.RegistryUnavailable("The manifest URL of the registry is not acceptable: " + url.Error.Detail);
        }

        var downloaded = await registry.DownloadManifestAsync(entry.ManifestUrl, cancellationToken);
        if (downloaded.IsFailure)
        {
            return downloaded.Error;
        }

        var bytes = downloaded.Value;
        if (!PluginSignature.Verify(bytes, entry.Signature, source.TrustedKeys))
        {
            return PluginErrors.SignatureInvalid();
        }

        var parsedManifest = PluginManifestParser.Parse(bytes);
        if (parsedManifest.IsFailure)
        {
            return parsedManifest.Error;
        }

        var manifest = parsedManifest.Value;
        if (manifest.Id != id)
        {
            return PluginErrors.ManifestMismatch($"the manifest is for plugin '{manifest.Id}', not '{id}'");
        }

        if (!SemanticVersion.TryParse(manifest.Version, out var declared) || declared.CompareTo(wanted) != 0)
        {
            return PluginErrors.ManifestMismatch($"the manifest is version '{manifest.Version}', not '{version}'");
        }

        VersionRange.TryParse(manifest.CoreCompat, out var range);
        if (!VersionRange.IsCompatibleWithCore(range, AppVersion.Version))
        {
            return PluginErrors.Incompatible(manifest.CoreCompat, AppVersion.Version);
        }

        var denied = PluginPermissionPolicy.Denied(manifest.Permissions);
        if (denied.Count > 0)
        {
            return PluginErrors.PermissionDenied(denied);
        }

        var difference = PluginPermissionPolicy.Difference(manifest.Permissions, approvedPermissions);
        if (difference.Count > 0)
        {
            return Error.Validation(difference, "approved_permissions must be exactly the permissions the plugin requests");
        }

        foreach (var type in manifest.Events)
        {
            if (!EventTypeCatalogRules.IsKnown(catalog, type))
            {
                return WebhookErrors.UnknownEventType(type);
            }
        }

        return new VerifiedPackage(manifest, Encoding.UTF8.GetString(bytes), entry.Signature);
    }
}
