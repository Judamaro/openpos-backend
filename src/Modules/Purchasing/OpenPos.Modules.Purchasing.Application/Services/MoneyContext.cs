// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Application.Services;

/// <summary>The base currency of the business: its code, the decimals of its minor unit and the rounding mode (documents are expressed in it).</summary>
/// <param name="Currency">ISO 4217 code.</param>
/// <param name="MinorUnits">Decimals of the minor unit.</param>
/// <param name="Mode">Rounding mode of the business.</param>
internal sealed record MoneyContext(string Currency, int MinorUnits, RoundingMode Mode)
{
    /// <summary>Reads the context from the business settings.</summary>
    /// <param name="settings">Reads the business settings.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The context (the Colombian peso when the wizard has not run, which the SetupGate prevents).</returns>
    public static async Task<MoneyContext> LoadAsync(IBusinessSettingsReader settings, CancellationToken cancellationToken)
    {
        var snapshot = await settings.GetAsync(cancellationToken);
        return snapshot is null ? new MoneyContext("COP", 2, RoundingMode.HalfUp) : new MoneyContext(snapshot.BaseCurrency, snapshot.CurrencyMinorUnits, snapshot.RoundingMode);
    }
}
