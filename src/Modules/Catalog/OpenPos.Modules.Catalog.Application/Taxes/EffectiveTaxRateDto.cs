// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Taxes;

/// <summary>A rate of the effective tax of a product.</summary>
/// <param name="RateId">The rate.</param>
/// <param name="Name">The name.</param>
/// <param name="Type">Whether the rate is a percentage or a fixed amount.</param>
/// <param name="Rate">The rate value.</param>
/// <param name="IsCompound">Whether the rate builds on the previous ones.</param>
/// <param name="FiscalCode">The fiscal code, or null.</param>
/// <param name="Sequence">The position in the application order.</param>
public sealed record EffectiveTaxRateDto(Guid RateId, string Name, TaxRateType Type, [property: RateString] decimal Rate, bool IsCompound, string? FiscalCode, int Sequence);
