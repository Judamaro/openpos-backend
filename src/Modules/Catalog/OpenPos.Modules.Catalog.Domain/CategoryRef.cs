// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>A category reduced to what the tree rules need.</summary>
/// <param name="Id">Identifier of the category.</param>
/// <param name="ParentId">Identifier of its parent, or null for a root.</param>
/// <param name="Name">Name of the category.</param>
public sealed record CategoryRef(Guid Id, Guid? ParentId, string Name);
