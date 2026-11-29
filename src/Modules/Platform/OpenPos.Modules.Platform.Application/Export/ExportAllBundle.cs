// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Export;

/// <summary>Constants of the full export bundle.</summary>
public static class ExportAllBundle
{
    /// <summary>Name of the bundle in <c>export_jobs.report</c>.</summary>
    public const string Name = "export-all";

    /// <summary>Version of the ZIP layout, written to <c>manifest.json</c> as <c>format_version</c>.</summary>
    public const int FormatVersion = 1;
}
