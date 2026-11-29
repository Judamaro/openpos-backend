// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Application.Reports;

/// <summary>Lets the export worker rebuild a CAJ-03 report from the effective filters stored with an export job (REP-02 RN-3).</summary>
/// <param name="name">The report name: <c>cash-differences</c> or <c>cash-differences-by-cashier</c>.</param>
/// <param name="handlers">The report handlers.</param>
internal sealed class CashReportDefinition(string name, CashReportHandlers handlers) : IReportDefinition
{
    /// <inheritdoc />
    public string Name => name;

    /// <inheritdoc />
    public async Task<Result<TabularReport>> BuildAsync(string parametersJson, CancellationToken cancellationToken = default)
    {
        var filters = JsonSerializer.Deserialize<CashReportFilters>(parametersJson, CashReportHandlers.FilterJson)
            ?? throw new InvalidOperationException("The stored report filters are empty.");
        return await handlers.BuildTableAsync(name, filters, cancellationToken);
    }
}
