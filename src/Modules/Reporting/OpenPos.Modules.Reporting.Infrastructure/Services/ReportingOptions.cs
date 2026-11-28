// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Infrastructure.Services;

/// <summary>Settings of the Reporting module (configuration section <c>Reporting</c>).</summary>
public sealed class ReportingOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string Section = "Reporting";

    /// <summary>Gets or sets the most rows of a synchronous export; above it the export runs as a job (REP-02 RN-3).</summary>
    public int SyncExportMaxRows { get; set; } = 10_000;

    /// <summary>Gets or sets how many days back the nightly job verifies the facts.</summary>
    public int VerificationDays { get; set; } = 3;
}
