// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Events;

namespace OpenPos.Modules.Catalog.Contracts.Events;

[IntegrationEventType("tax.rate_updated")]
public sealed record TaxRateUpdated(Guid RateId, string Name, string Change, IReadOnlyList<FieldChange> Changes) : IIntegrationEvent;

[IntegrationEventType("tax.profile_updated")]
public sealed record TaxProfileUpdated(Guid ProfileId, string Name, string Change, IReadOnlyList<Guid> RateIds, bool IsDefault) : IIntegrationEvent;

[IntegrationEventType("product.created")]
public sealed record ProductCreated(Guid ProductId, Guid VariantId, string Sku, string Name, Guid? CategoryId, string Source) : IIntegrationEvent;

[IntegrationEventType("product.updated")]
public sealed record ProductUpdated(Guid ProductId, Guid VariantId, IReadOnlyList<string> ChangedFields, string Source) : IIntegrationEvent;

[IntegrationEventType("product.archived")]
public sealed record ProductArchived(Guid ProductId, Guid VariantId, string Sku) : IIntegrationEvent;

[IntegrationEventType("price.changed")]
public sealed record PriceChanged(Guid VariantId, Guid ProductId, string Sku, decimal? OldPrice, decimal NewPrice, decimal? OldCost, decimal NewCost, string? Reason)
    : IIntegrationEvent;

[IntegrationEventType("import.completed")]
public sealed record ImportCompleted(Guid JobId, string Type, string Mode, int TotalRows, int Created, int Updated, int Unchanged, int Skipped) : IIntegrationEvent;
