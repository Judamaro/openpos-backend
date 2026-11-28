// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>Partial update of a category. Unset fields stay as they are.</summary>
/// <param name="Name">New name.</param>
/// <param name="ParentId">New parent; an explicit null moves the category to the root.</param>
/// <param name="CodePrefix">New SKU prefix.</param>
/// <param name="TaxProfileId">New tax profile; an explicit null clears it.</param>
/// <param name="SortOrder">New sort order.</param>
/// <param name="Color">New color; an explicit null clears it.</param>
/// <param name="Status">New lifecycle status.</param>
public sealed record CategoryPatch(
    string? Name = null,
    Patchable<Guid?> ParentId = default,
    string? CodePrefix = null,
    Patchable<Guid?> TaxProfileId = default,
    int? SortOrder = null,
    Patchable<string?> Color = default,
    ItemStatus? Status = null);
