// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>Raised when a product is archived.</summary>
/// <param name="ProductId">The archived product.</param>
public sealed record ProductArchivedDomainEvent(Guid ProductId) : DomainEvent;

/// <summary>Raised when an archived product is restored.</summary>
/// <param name="ProductId">The restored product.</param>
public sealed record ProductRestoredDomainEvent(Guid ProductId) : DomainEvent;

/// <summary>Raised when the price or the cost of a variant changes.</summary>
/// <param name="VariantId">The variant.</param>
/// <param name="ProductId">The product the variant belongs to.</param>
/// <param name="OldPrice">The price before the change.</param>
/// <param name="NewPrice">The price after the change.</param>
/// <param name="OldCost">The cost before the change.</param>
/// <param name="NewCost">The cost after the change.</param>
/// <param name="Reason">The reason given for the change, if any.</param>
public sealed record VariantPriceChangedDomainEvent(Guid VariantId, Guid ProductId, decimal OldPrice, decimal NewPrice, decimal OldCost, decimal NewCost, string? Reason) : DomainEvent;
