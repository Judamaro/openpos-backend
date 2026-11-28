// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>Options of a product import (stored as JSON on the job).</summary>
/// <param name="Delimiter">The CSV delimiter, a comma or a semicolon.</param>
/// <param name="SkipInvalid">Whether invalid rows are skipped instead of blocking the import.</param>
/// <param name="CreateMissingCategories">Whether unknown categories are created.</param>
public sealed record ImportOptions(char Delimiter, bool SkipInvalid, bool CreateMissingCategories);
