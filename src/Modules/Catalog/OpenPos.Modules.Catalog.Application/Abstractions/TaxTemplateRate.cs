// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>A rate of a tax template.</summary>
/// <param name="Name">The name.</param>
/// <param name="Type">Whether the rate is a percentage or a fixed amount.</param>
/// <param name="Rate">The rate value.</param>
/// <param name="IsCompound">Whether the rate builds on the previous ones.</param>
/// <param name="FiscalCode">The fiscal code, or null.</param>
public sealed record TaxTemplateRate(string Name, TaxRateType Type, decimal Rate, bool IsCompound, string? FiscalCode);
