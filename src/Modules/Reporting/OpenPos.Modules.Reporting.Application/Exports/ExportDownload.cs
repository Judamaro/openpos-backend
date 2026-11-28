// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Exports;

/// <summary>The file of a finished export. The caller disposes it.</summary>
/// <param name="Content">The asset with the bytes.</param>
/// <param name="FileName">The file name offered to the client.</param>
public sealed record ExportDownload(AssetContent Content, string FileName);
