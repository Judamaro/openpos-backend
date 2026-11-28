// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure;

/// <summary>Options of the filesystem asset store, bound from the <c>Assets</c> configuration section.</summary>
internal sealed class AssetStoreOptions
{
    /// <summary>Name of the configuration section the options are bound from.</summary>
    public const string Section = "Assets";

    /// <summary>Gets or sets the root folder of the filesystem store (the <c>assets</c> volume in the compose file).</summary>
    [Required]
    public string Path { get; set; } = "assets";
}
