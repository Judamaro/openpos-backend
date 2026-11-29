// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Application.Abstractions.Reporting;

/// <summary>File format of a report export (REP-02).</summary>
public enum ExportFormat
{
    /// <summary>CSV, UTF-8 with BOM.</summary>
    Csv,

    /// <summary>PDF.</summary>
    Pdf,
}
