// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Taxes;

/// <summary>The effective tax of a product at an instant.</summary>
/// <param name="ProductId">The product.</param>
/// <param name="At">The instant the tax was evaluated at.</param>
/// <param name="LocalDate">The business-local date used to evaluate the rates.</param>
/// <param name="ProfileId">The resolved profile, or null when nothing applies.</param>
/// <param name="ProfileName">The name of the resolved profile, or null.</param>
/// <param name="Source">Where the profile was found, or null.</param>
/// <param name="Rates">The rates valid at the instant, in application order.</param>
public sealed record EffectiveTaxDto(
    Guid ProductId,
    DateTimeOffset At,
    DateOnly LocalDate,
    Guid? ProfileId,
    string? ProfileName,
    TaxSource? Source,
    IReadOnlyList<EffectiveTaxRateDto> Rates);
