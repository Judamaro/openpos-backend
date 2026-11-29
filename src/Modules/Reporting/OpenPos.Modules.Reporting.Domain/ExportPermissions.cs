// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Domain;

/// <summary>Which permission lets a user see and download the export job of a report: reports use <c>reports.export</c>, the audit trail <c>audit.export</c>, the full export <c>system.data.export_all</c>.</summary>
public static class ExportPermissions
{
    /// <summary>Name of the audit trail export in <c>export_jobs.report</c>.</summary>
    public const string AuditReport = "audit";

    /// <summary>Name of the full data export in <c>export_jobs.report</c>.</summary>
    public const string ExportAllReport = "export-all";

    /// <summary>Gets the permission needed to read the job of a report.</summary>
    /// <param name="report">The report name stored with the job.</param>
    /// <returns>The permission code.</returns>
    public static string For(string report) => report switch
    {
        AuditReport => PermissionCodes.AuditExport,
        ExportAllReport => PermissionCodes.SystemDataExportAll,
        _ => PermissionCodes.ReportsExport,
    };
}
