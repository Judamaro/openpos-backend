// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Modules.Organization.Contracts;

public sealed record CurrencyInfo(string Code, string Name, int MinorUnits, string Symbol);

public enum DenominationKind
{
    Bill,
    Coin,
}

public sealed record DenominationInfo(string CurrencyCode, decimal Value, DenominationKind Kind);

/// <summary>ISO 4217 reference data and the cash denominations used for the cash count (CAJ-02).</summary>
public interface ICurrencyCatalog
{
    Task<CurrencyInfo?> FindAsync(string code, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CurrencyInfo>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Denominations of a currency, largest first. Empty when none are configured.</summary>
    Task<IReadOnlyList<DenominationInfo>> GetDenominationsAsync(string currencyCode, CancellationToken cancellationToken = default);
}
