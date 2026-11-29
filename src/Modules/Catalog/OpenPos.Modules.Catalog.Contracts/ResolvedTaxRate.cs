// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Contracts;

/// <summary>One rate of a resolved profile. <c>Rate</c> is a fraction in percent units (19 = 19 %) for <c>Percent</c>, an amount per unit for <c>FixedPerUnit</c>.</summary>
/// <param name="RateId">The rate.</param>
/// <param name="Name">The name.</param>
/// <param name="Type">Whether the rate is a percentage or a fixed amount.</param>
/// <param name="Rate">The rate value.</param>
/// <param name="IsCompound">Whether the rate builds on the previous ones.</param>
/// <param name="FiscalCode">The fiscal code, or null.</param>
/// <param name="Sequence">The position in the application order.</param>
public sealed record ResolvedTaxRate(Guid RateId, string Name, TaxRateType Type, decimal Rate, bool IsCompound, string? FiscalCode, int Sequence);
