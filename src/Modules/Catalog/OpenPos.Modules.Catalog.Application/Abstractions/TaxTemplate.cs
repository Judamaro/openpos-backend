// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>The default profile is applied only when the business has none yet.</summary>
/// <param name="Rates">The rates of the template.</param>
/// <param name="Profiles">The profiles of the template.</param>
/// <param name="DefaultProfileName">The profile to make the default, or null for none.</param>
public sealed record TaxTemplate(IReadOnlyList<TaxTemplateRate> Rates, IReadOnlyList<TaxTemplateProfile> Profiles, string? DefaultProfileName);
