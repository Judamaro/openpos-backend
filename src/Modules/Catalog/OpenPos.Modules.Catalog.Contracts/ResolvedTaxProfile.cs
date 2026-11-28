// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Contracts;

/// <summary>The tax profile that applies to a variant at an instant, with its rates in application order (compound rates build on the previous ones).</summary>
/// <param name="ProfileId">The profile.</param>
/// <param name="ProfileName">The name of the profile.</param>
/// <param name="Source">Where the profile was found (product, category, ancestor category or business default).</param>
/// <param name="Rates">The rates valid at the instant, in application order.</param>
public sealed record ResolvedTaxProfile(Guid ProfileId, string ProfileName, TaxSource Source, IReadOnlyList<ResolvedTaxRate> Rates);
