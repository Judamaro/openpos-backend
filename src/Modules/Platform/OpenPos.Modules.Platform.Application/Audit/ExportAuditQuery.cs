// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Audit;

/// <summary>GET /audit/export: the filtered audit trail as a file (SEG-01 RN-6). Needs <c>audit.export</c> and is itself audited; over 10,000 rows it becomes an export job.</summary>
/// <param name="Filter">The filters.</param>
/// <param name="Options">How to render the file.</param>
[Audited(PermissionCodes.AuditExport)]
public sealed record ExportAuditQuery(AuditFilter Filter, ReportExportOptions Options) : IQuery<ReportExportOutcome>;
