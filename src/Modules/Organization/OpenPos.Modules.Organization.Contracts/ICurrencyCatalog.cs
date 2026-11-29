// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Modules.Organization.Contracts;

/// <summary>An ISO 4217 currency.</summary>
/// <param name="Code">Alphabetic code.</param>
/// <param name="Name">English name.</param>
/// <param name="MinorUnits">Decimals of the minor unit.</param>
/// <param name="Symbol">Currency symbol.</param>
public sealed record CurrencyInfo(string Code, string Name, int MinorUnits, string Symbol);

/// <summary>Whether a denomination is a bill or a coin.</summary>
public enum DenominationKind
{
    /// <summary>A banknote.</summary>
    Bill,

    /// <summary>A coin.</summary>
    Coin,
}

/// <summary>A bill or coin of a currency.</summary>
/// <param name="CurrencyCode">Code of the currency.</param>
/// <param name="Value">Face value.</param>
/// <param name="Kind">Bill or coin.</param>
public sealed record DenominationInfo(string CurrencyCode, [property: MoneyString] decimal Value, DenominationKind Kind);

/// <summary>ISO 4217 reference data and the cash denominations used for the cash count (CAJ-02).</summary>
public interface ICurrencyCatalog
{
    /// <summary>Finds a currency by code.</summary>
    /// <param name="code">ISO 4217 code.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The currency, or null when unknown.</returns>
    Task<CurrencyInfo?> FindAsync(string code, CancellationToken cancellationToken = default);

    /// <summary>Lists every currency ordered by code.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The currencies.</returns>
    Task<IReadOnlyList<CurrencyInfo>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Denominations of a currency, largest first. Empty when none are configured.</summary>
    /// <param name="currencyCode">ISO 4217 code.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The denominations.</returns>
    Task<IReadOnlyList<DenominationInfo>> GetDenominationsAsync(string currencyCode, CancellationToken cancellationToken = default);
}
