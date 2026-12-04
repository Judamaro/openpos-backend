// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Reports;

/// <summary>Lets the export worker rebuild a sales, payments or margin report from the parameters stored with the job (the caller was authorized when it was created).</summary>
/// <param name="kind">The report this definition builds.</param>
/// <param name="service">The report service.</param>
/// <param name="access">Rechecks the margin access of the job creator when the job runs.</param>
public sealed class ReportDefinition(ReportKind kind, ReportService service, ReportAccess access) : IReportDefinition
{
    /// <inheritdoc />
    public string Name => kind switch { ReportKind.Sales => "sales", ReportKind.Margin => "margin", _ => "payments" };

    /// <inheritdoc />
    public async Task<Result<TabularReport>> BuildAsync(string parametersJson, CancellationToken cancellationToken = default)
    {
        var parameters = ReportParameters.FromJson(parametersJson);
        if (kind == ReportKind.Margin)
        {
            Result allowed = await access.EnsureStillAllowedAsync(PermissionCodes.ReportsMarginRead, parameters.BranchIds, cancellationToken);
            if (allowed.IsFailure)
            {
                return allowed.Error;
            }
        }

        Result<ReportResultDto> result = await service.RunAsync(parameters, cancellationToken);
        return result.IsFailure ? result.Error : await service.ToTabularAsync(parameters, result.Value, cancellationToken);
    }
}
