// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>A profile of a tax template.</summary>
/// <param name="Name">The name.</param>
/// <param name="RateNames">The names of its rates, in application order.</param>
public sealed record TaxTemplateProfile(string Name, IReadOnlyList<string> RateNames);
