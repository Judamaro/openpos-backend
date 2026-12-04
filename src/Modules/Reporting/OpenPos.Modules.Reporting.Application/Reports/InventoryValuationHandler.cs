// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Reports;

/// <summary>Handler of GET /reports/inventory-valuation (REP-05): JSON, or the CSV / PDF through <see cref="IReportExportService"/> (<c>reports.export</c>, audit, 10,000-row limit).</summary>
/// <param name="service">The valuation service.</param>
/// <param name="exports">The export service.</param>
internal sealed class InventoryValuationHandler(InventoryValuationService service, IReportExportService exports) : IQueryHandler<InventoryValuationQuery, InventoryValuationResponse>
{
    /// <inheritdoc />
    public async Task<Result<InventoryValuationResponse>> Handle(InventoryValuationQuery query, CancellationToken cancellationToken)
    {
        var request = query.Request;
        var options = ReportExportOptions.Parse(request.Format, request.Delimiter, request.PageSize);
        if (options.IsFailure)
        {
            return options.Error;
        }

        Result<InventoryValuationParameters> parameters = await service.ResolveAsync(request, cancellationToken);
        if (parameters.IsFailure)
        {
            return parameters.Error;
        }

        Result<InventoryValuationResultDto> result = await service.RunAsync(parameters.Value, cancellationToken);
        if (result.IsFailure)
        {
            return result.Error;
        }

        if (options.Value is not { } export)
        {
            return new InventoryValuationResponse(result.Value, null, null);
        }

        Result<TabularReport> table = await service.ToTabularAsync(parameters.Value, result.Value, cancellationToken);
        if (table.IsFailure)
        {
            return table.Error;
        }

        Result<ReportExportOutcome> outcome = await exports.ExportAsync(
            new ReportExportRequest("inventory-valuation", export, parameters.Value.ToJson(), null, null),
            table.Value,
            cancellationToken);
        return outcome.IsFailure ? outcome.Error : new InventoryValuationResponse(null, outcome.Value.File, outcome.Value.JobId);
    }
}
