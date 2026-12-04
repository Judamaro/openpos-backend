// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Reports;

/// <summary>Lets the export worker rebuild the inventory valuation from the parameters stored with the job: the snapshot is taken when the job runs.</summary>
/// <param name="service">The valuation service.</param>
/// <param name="access">Rechecks the inventory access of the job creator when the job runs.</param>
public sealed class InventoryValuationDefinition(InventoryValuationService service, ReportAccess access) : IReportDefinition
{
    /// <inheritdoc />
    public string Name => "inventory-valuation";

    /// <inheritdoc />
    public async Task<Result<TabularReport>> BuildAsync(string parametersJson, CancellationToken cancellationToken = default)
    {
        var parameters = InventoryValuationParameters.FromJson(parametersJson);
        Result allowed = await access.EnsureStillAllowedAsync(PermissionCodes.ReportsInventoryRead, parameters.BranchIds, cancellationToken);
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        Result<InventoryValuationResultDto> result = await service.RunAsync(parameters, cancellationToken);
        return result.IsFailure ? result.Error : await service.ToTabularAsync(parameters, result.Value, cancellationToken);
    }
}
