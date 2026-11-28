// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>A category as seen by the tax resolution: its own profile and its parent.</summary>
/// <param name="Id">The category.</param>
/// <param name="ParentId">The parent category, or null for a root.</param>
/// <param name="TaxProfileId">The tax profile of the category, or null to inherit.</param>
public sealed record TaxCategoryNode(Guid Id, Guid? ParentId, Guid? TaxProfileId);
