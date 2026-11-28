// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Contracts.Events;

/// <summary>An asynchronous report export finished and its file can be downloaded until <c>ExpiresAt</c> (REP-02 RN-3).</summary>
/// <param name="JobId">The export job.</param>
/// <param name="Report">The report name (<c>sales</c>, <c>payments</c>, <c>cash-differences</c>, ...).</param>
/// <param name="Format">The file format: <c>CSV</c> or <c>PDF</c>.</param>
/// <param name="RowCount">The rows of the report.</param>
/// <param name="RequestedBy">The user that asked for the export.</param>
/// <param name="ExpiresAt">When the download link expires (24 hours after completion).</param>
[IntegrationEventType("export.completed")]
public sealed record ExportCompleted(Guid JobId, string Report, string Format, int RowCount, Guid RequestedBy, DateTimeOffset ExpiresAt) : IIntegrationEvent;
