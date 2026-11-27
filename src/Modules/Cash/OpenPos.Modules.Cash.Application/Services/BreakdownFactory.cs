// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Modules.Cash.Application.Sessions;
using OpenPos.Modules.Cash.Domain;
using OpenPos.Modules.Organization.Contracts;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Cash.Application.Services;

/// <summary>Turns the denominations sent by a client into a <see cref="CashBreakdown"/>, checking them against the denominations of the base currency.</summary>
public sealed class BreakdownFactory(IBusinessSettingsReader business, ICurrencyCatalog currencies)
{
    /// <summary>Null (no breakdown) when <paramref name="lines"/> is null or empty.</summary>
    public async Task<Result<CashBreakdown?>> BuildAsync(IReadOnlyList<BreakdownLine>? lines, CancellationToken cancellationToken)
    {
        if (lines is null or { Count: 0 })
        {
            return Result<CashBreakdown?>.Success(null);
        }

        var settings = await business.GetAsync(cancellationToken);
        if (settings is not null)
        {
            var denominations = await currencies.GetDenominationsAsync(settings.BaseCurrency, cancellationToken);
            if (denominations.Count > 0)
            {
                var allowed = denominations.Select(d => d.Value).ToHashSet();
                for (var i = 0; i < lines.Count; i++)
                {
                    if (!allowed.Contains(lines[i].Value))
                    {
                        return Error.Validation($"breakdown[{i}].value", $"{lines[i].Value:0.####} is not a denomination of {settings.BaseCurrency}", "invalid_denomination");
                    }
                }
            }
        }

        var created = CashBreakdown.Create(lines.Select(l => (l.Value, l.Count)));
        return created.IsFailure ? created.Error : Result<CashBreakdown?>.Success(created.Value);
    }
}
