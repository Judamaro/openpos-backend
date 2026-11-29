// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Audit;

/// <summary>Lets the export worker rebuild an audit export from the parameters stored with its job.</summary>
/// <param name="reader">The audit reader.</param>
public sealed class AuditReportDefinition(IAuditReader reader) : IReportDefinition
{
    /// <inheritdoc />
    public string Name => AuditReport.Name;

    /// <inheritdoc />
    public async Task<Result<TabularReport>> BuildAsync(string parametersJson, CancellationToken cancellationToken = default)
    {
        var filter = AuditFilter.FromJson(parametersJson);
        var entries = await reader.ListForExportAsync(filter, AuditReport.MaxRows, cancellationToken);
        return AuditReport.Build(entries, filter);
    }
}
