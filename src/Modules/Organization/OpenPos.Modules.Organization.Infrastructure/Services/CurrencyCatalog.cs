// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Services;

/// <summary>Dapper implementation of <see cref="ICurrencyCatalog"/>.</summary>
/// <param name="session">The shared database session.</param>
internal sealed class CurrencyCatalog(IDbSession session) : ICurrencyCatalog
{
    /// <inheritdoc />
    public async Task<CurrencyInfo?> FindAsync(string code, CancellationToken cancellationToken = default) =>
        Map(await session.QuerySingleOrDefaultAsync<Row>("SELECT code, name, minor_units, symbol FROM organization.currencies WHERE code = @code", new { code }, cancellationToken));

    /// <inheritdoc />
    public async Task<IReadOnlyList<CurrencyInfo>> ListAsync(CancellationToken cancellationToken = default) =>
        (await session.QueryAsync<Row>("SELECT code, name, minor_units, symbol FROM organization.currencies ORDER BY code", cancellationToken: cancellationToken)).Select(row => Map(row)!).ToList();

    /// <inheritdoc />
    public async Task<IReadOnlyList<DenominationInfo>> GetDenominationsAsync(string currencyCode, CancellationToken cancellationToken = default) =>
        (await session.QueryAsync<DenominationRow>(
            "SELECT currency_code, value, kind FROM organization.currency_denominations WHERE currency_code = @currencyCode ORDER BY value DESC",
            new { currencyCode },
            cancellationToken))
        .Select(row => new DenominationInfo(row.CurrencyCode.Trim(), row.Value, row.Kind == "COIN" ? DenominationKind.Coin : DenominationKind.Bill))
        .ToList();

    private static CurrencyInfo? Map(Row? row) => row is null ? null : new CurrencyInfo(row.Code.Trim(), row.Name, row.MinorUnits, row.Symbol);

    private sealed class Row
    {
        public string Code { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public int MinorUnits { get; set; }

        public string Symbol { get; set; } = string.Empty;
    }

    private sealed class DenominationRow
    {
        public string CurrencyCode { get; set; } = string.Empty;

        public decimal Value { get; set; }

        public string Kind { get; set; } = string.Empty;
    }
}
