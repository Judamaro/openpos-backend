// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Contracts.Events;

/// <summary>Published when a tax rate is created, changed or deleted.</summary>
/// <param name="RateId">The rate.</param>
/// <param name="Name">The name of the rate.</param>
/// <param name="Change">What happened (created, updated, deleted).</param>
/// <param name="Changes">The fields that changed.</param>
[IntegrationEventType("tax.rate_updated")]
public sealed record TaxRateUpdated(Guid RateId, string Name, string Change, IReadOnlyList<FieldChange> Changes) : IIntegrationEvent;

/// <summary>Published when a tax profile is created, changed or deleted.</summary>
/// <param name="ProfileId">The profile.</param>
/// <param name="Name">The name of the profile.</param>
/// <param name="Change">What happened (created, updated, deleted).</param>
/// <param name="RateIds">The rates of the profile in application order.</param>
/// <param name="IsDefault">Whether the profile is the business default.</param>
[IntegrationEventType("tax.profile_updated")]
public sealed record TaxProfileUpdated(Guid ProfileId, string Name, string Change, IReadOnlyList<Guid> RateIds, bool IsDefault) : IIntegrationEvent;

/// <summary>Published when a product is created.</summary>
/// <param name="ProductId">The product.</param>
/// <param name="VariantId">Its default variant.</param>
/// <param name="Sku">The SKU of the variant.</param>
/// <param name="Name">The name of the product.</param>
/// <param name="CategoryId">The category, or null.</param>
/// <param name="Source">Where the change came from (for example manual or import).</param>
[IntegrationEventType("product.created")]
public sealed record ProductCreated(Guid ProductId, Guid VariantId, string Sku, string Name, Guid? CategoryId, string Source) : IIntegrationEvent;

/// <summary>Published when a product or its variant is updated.</summary>
/// <param name="ProductId">The product.</param>
/// <param name="VariantId">Its default variant.</param>
/// <param name="ChangedFields">The names of the fields that changed.</param>
/// <param name="Source">Where the change came from (for example manual or import).</param>
[IntegrationEventType("product.updated")]
public sealed record ProductUpdated(Guid ProductId, Guid VariantId, IReadOnlyList<string> ChangedFields, string Source) : IIntegrationEvent;

/// <summary>Published when a product is archived.</summary>
/// <param name="ProductId">The product.</param>
/// <param name="VariantId">Its default variant.</param>
/// <param name="Sku">The SKU of the variant.</param>
[IntegrationEventType("product.archived")]
public sealed record ProductArchived(Guid ProductId, Guid VariantId, string Sku) : IIntegrationEvent;

/// <summary>Published when a variant is added to a product (CAT-02).</summary>
/// <param name="VariantId">The variant.</param>
/// <param name="ProductId">The product.</param>
/// <param name="Sku">The SKU of the variant.</param>
/// <param name="NameSuffix">The suffix derived from the option values, or null.</param>
[IntegrationEventType("variant.created")]
public sealed record VariantCreated(Guid VariantId, Guid ProductId, string Sku, string? NameSuffix) : IIntegrationEvent;

/// <summary>Published when a variant changes (SKU, threshold, barcodes, option values, default flag).</summary>
/// <param name="VariantId">The variant.</param>
/// <param name="ProductId">The product.</param>
/// <param name="Sku">The SKU of the variant.</param>
/// <param name="ChangedFields">The names of the fields that changed.</param>
[IntegrationEventType("variant.updated")]
public sealed record VariantUpdated(Guid VariantId, Guid ProductId, string Sku, IReadOnlyList<string> ChangedFields) : IIntegrationEvent;

/// <summary>Published when a variant is archived.</summary>
/// <param name="VariantId">The variant.</param>
/// <param name="ProductId">The product.</param>
/// <param name="Sku">The SKU of the variant.</param>
[IntegrationEventType("variant.archived")]
public sealed record VariantArchived(Guid VariantId, Guid ProductId, string Sku) : IIntegrationEvent;

/// <summary>Published when an archived variant is restored.</summary>
/// <param name="VariantId">The variant.</param>
/// <param name="ProductId">The product.</param>
/// <param name="Sku">The SKU of the variant.</param>
[IntegrationEventType("variant.restored")]
public sealed record VariantRestored(Guid VariantId, Guid ProductId, string Sku) : IIntegrationEvent;

/// <summary>Published when the price or the cost of a variant changes.</summary>
/// <param name="VariantId">The variant.</param>
/// <param name="ProductId">The product.</param>
/// <param name="Sku">The SKU of the variant.</param>
/// <param name="OldPrice">The price before the change, or null for a new variant.</param>
/// <param name="NewPrice">The price after the change.</param>
/// <param name="OldCost">The cost before the change, or null for a new variant.</param>
/// <param name="NewCost">The cost after the change.</param>
/// <param name="Reason">The reason given, if any.</param>
[IntegrationEventType("price.changed")]
public sealed record PriceChanged(Guid VariantId, Guid ProductId, string Sku, [property: MoneyString] decimal? OldPrice, [property: MoneyString] decimal NewPrice, [property: MoneyString] decimal? OldCost, [property: MoneyString] decimal NewCost, string? Reason)
    : IIntegrationEvent;

/// <summary>Published when a product import finishes.</summary>
/// <param name="JobId">The import job.</param>
/// <param name="Type">The job type.</param>
/// <param name="Mode">The import mode.</param>
/// <param name="TotalRows">The rows read.</param>
/// <param name="Created">The products created.</param>
/// <param name="Updated">The products updated.</param>
/// <param name="Unchanged">The rows that changed nothing.</param>
/// <param name="Skipped">The rows skipped.</param>
[IntegrationEventType("import.completed")]
public sealed record ImportCompleted(Guid JobId, string Type, string Mode, int TotalRows, int Created, int Updated, int Unchanged, int Skipped) : IIntegrationEvent;

/// <summary>Published when a modifier group is created (CAT-05).</summary>
/// <param name="GroupId">The group.</param>
/// <param name="Name">The name of the group.</param>
/// <param name="OptionCount">The number of options.</param>
[IntegrationEventType("modifier_group.created")]
public sealed record ModifierGroupCreated(Guid GroupId, string Name, int OptionCount) : IIntegrationEvent;

/// <summary>Published when a modifier group changes (fields, options, restore).</summary>
/// <param name="GroupId">The group.</param>
/// <param name="Name">The name of the group.</param>
/// <param name="ChangedFields">The names of the fields that changed.</param>
[IntegrationEventType("modifier_group.updated")]
public sealed record ModifierGroupUpdated(Guid GroupId, string Name, IReadOnlyList<string> ChangedFields) : IIntegrationEvent;

/// <summary>Published when a modifier group is archived.</summary>
/// <param name="GroupId">The group.</param>
/// <param name="Name">The name of the group.</param>
[IntegrationEventType("modifier_group.archived")]
public sealed record ModifierGroupArchived(Guid GroupId, string Name) : IIntegrationEvent;
