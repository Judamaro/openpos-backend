// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Taxes;

/// <summary>Result of importing a tax template.</summary>
/// <param name="Template">The template code.</param>
/// <param name="RatesCreated">The rates created.</param>
/// <param name="ProfilesCreated">The profiles created.</param>
/// <param name="Skipped">The rates and profiles that already existed.</param>
/// <param name="DefaultProfileId">The profile made the default, or null.</param>
public sealed record TaxTemplateImportDto(string Template, int RatesCreated, int ProfilesCreated, int Skipped, Guid? DefaultProfileId);
