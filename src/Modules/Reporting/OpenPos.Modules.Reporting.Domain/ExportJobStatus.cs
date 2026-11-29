// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Domain;

/// <summary>State of an export job (REP-02).</summary>
public enum ExportJobStatus
{
    /// <summary>Waiting for the worker.</summary>
    Pending,

    /// <summary>The worker is building the file.</summary>
    Processing,

    /// <summary>The file is ready (until it expires).</summary>
    Completed,

    /// <summary>The build failed.</summary>
    Failed,

    /// <summary>The file was deleted after the 24-hour window.</summary>
    Expired,
}
