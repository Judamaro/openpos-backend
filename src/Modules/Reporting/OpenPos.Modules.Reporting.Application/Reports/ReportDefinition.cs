// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Reports;

/// <summary>Lets the export worker rebuild a sales or payments report from the parameters stored with the job (the caller was authorized when it was created).</summary>
/// <param name="kind">The report this definition builds.</param>
/// <param name="service">The report service.</param>
public sealed class ReportDefinition(ReportKind kind, ReportService service) : IReportDefinition
{
    /// <inheritdoc />
    public string Name => kind == ReportKind.Sales ? "sales" : "payments";

    /// <inheritdoc />
    public async Task<Result<TabularReport>> BuildAsync(string parametersJson, CancellationToken cancellationToken = default)
    {
        var parameters = ReportParameters.FromJson(parametersJson);
        Result<ReportResultDto> result = await service.RunAsync(parameters, cancellationToken);
        return result.IsFailure ? result.Error : await service.ToTabularAsync(parameters, result.Value, cancellationToken);
    }
}
