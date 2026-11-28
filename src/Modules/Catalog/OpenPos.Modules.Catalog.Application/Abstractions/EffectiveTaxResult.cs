// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>The effective tax of a product at an instant.</summary>
/// <param name="LocalDate">The business-local date used to evaluate the rates.</param>
/// <param name="Profile">The resolved profile, or null when nothing applies.</param>
public sealed record EffectiveTaxResult(DateOnly LocalDate, ResolvedTaxProfile? Profile);
