// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Modifiers;

/// <summary>Lists the modifier groups.</summary>
/// <param name="Status">Only groups with this status, or null.</param>
public sealed record ListModifierGroupsQuery(ItemStatus? Status) : IQuery<IReadOnlyList<ModifierGroupDto>>;

/// <summary>Gets a modifier group.</summary>
/// <param name="Id">The group.</param>
public sealed record GetModifierGroupQuery(Guid Id) : IQuery<ModifierGroupDto>;

/// <summary>Creates a modifier group with its options.</summary>
/// <param name="Id">A client-supplied id, or null.</param>
/// <param name="Name">The name.</param>
/// <param name="MinSelect">The least options to pick.</param>
/// <param name="MaxSelect">The most options to pick.</param>
/// <param name="Options">The options.</param>
public sealed record CreateModifierGroupCommand([property: ClientGeneratedId] Guid? Id, string Name, int MinSelect, int MaxSelect, IReadOnlyList<ModifierOptionInput> Options) : ICommand<ModifierGroupDto>;

/// <summary>Updates a modifier group; when the options are given they replace the current ones.</summary>
/// <param name="Id">The group.</param>
/// <param name="ExpectedVersion">The version the client saw (<c>If-Match</c>).</param>
/// <param name="Name">The new name, or null.</param>
/// <param name="MinSelect">The new minimum, or null.</param>
/// <param name="MaxSelect">The new maximum, or null.</param>
/// <param name="Options">The complete options, or null to keep them.</param>
public sealed record UpdateModifierGroupCommand(Guid Id, int ExpectedVersion, string? Name, int? MinSelect, int? MaxSelect, IReadOnlyList<ModifierOptionInput>? Options) : ICommand<ModifierGroupDto>;

/// <summary>Archives a modifier group: it leaves the products and the POS.</summary>
/// <param name="Id">The group.</param>
public sealed record ArchiveModifierGroupCommand(Guid Id) : ICommand<ModifierGroupDto>;

/// <summary>Restores an archived modifier group.</summary>
/// <param name="Id">The group.</param>
public sealed record RestoreModifierGroupCommand(Guid Id) : ICommand<ModifierGroupDto>;

/// <summary>Replaces the modifier groups of a product (CAT-05 RN-2).</summary>
/// <param name="ProductId">The product.</param>
/// <param name="ExpectedVersion">The product version the caller read (<c>If-Match</c>).</param>
/// <param name="GroupIds">The groups in presentation order, at most 10.</param>
public sealed record SetProductModifierGroupsCommand(Guid ProductId, int ExpectedVersion, IReadOnlyList<Guid> GroupIds) : ICommand<ProductDto>;

/// <summary>Handles the modifier group queries and commands (CAT-05).</summary>
/// <param name="groups">The modifier group repository.</param>
/// <param name="products">The product repository.</param>
/// <param name="queries">The product read side.</param>
/// <param name="unitOfWork">The unit of work.</param>
/// <param name="clock">The clock.</param>
/// <param name="audit">The audit log.</param>
/// <param name="events">The event bus.</param>
internal sealed class ModifierHandlers(
    IModifierGroupRepository groups,
    IProductRepository products,
    IProductQueries queries,
    ICatalogUnitOfWork unitOfWork,
    IClock clock,
    IAuditLog audit,
    IEventBus events) :
    IQueryHandler<ListModifierGroupsQuery, IReadOnlyList<ModifierGroupDto>>,
    IQueryHandler<GetModifierGroupQuery, ModifierGroupDto>,
    ICommandHandler<CreateModifierGroupCommand, ModifierGroupDto>,
    ICommandHandler<UpdateModifierGroupCommand, ModifierGroupDto>,
    ICommandHandler<ArchiveModifierGroupCommand, ModifierGroupDto>,
    ICommandHandler<RestoreModifierGroupCommand, ModifierGroupDto>,
    ICommandHandler<SetProductModifierGroupsCommand, ProductDto>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<ModifierGroupDto>>> Handle(ListModifierGroupsQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<ModifierGroupDto>>.Success([.. (await groups.ListAsync(query.Status, cancellationToken)).Select(ModifierGroupDto.From)]);

    /// <inheritdoc />
    public async Task<Result<ModifierGroupDto>> Handle(GetModifierGroupQuery query, CancellationToken cancellationToken) =>
        await groups.GetAsync(query.Id, cancellationToken) is { } group ? ModifierGroupDto.From(group) : ModifierErrors.NotFound();

    /// <inheritdoc />
    public async Task<Result<ModifierGroupDto>> Handle(CreateModifierGroupCommand command, CancellationToken cancellationToken)
    {
        var created = ModifierGroup.Create(command.Id, command.Name, command.MinSelect, command.MaxSelect, command.Options ?? []);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var group = created.Value;
        var satisfiable = group.CheckSatisfiable();
        if (satisfiable.IsFailure)
        {
            return satisfiable.Error;
        }

        var consumption = await CheckConsumptionAsync(command.Options ?? [], cancellationToken);
        if (consumption.IsFailure)
        {
            return consumption.Error;
        }

        groups.Add(group);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var dto = ModifierGroupDto.From(group);
        await audit.RecordAsync(new AuditEntry("catalog.modifier_group.created", "modifier_group", group.Id.ToString(), After: dto), cancellationToken);
        await events.PublishAsync(new ModifierGroupCreated(group.Id, group.Name, group.Options.Count), cancellationToken: cancellationToken);
        return dto;
    }

    /// <inheritdoc />
    public async Task<Result<ModifierGroupDto>> Handle(UpdateModifierGroupCommand command, CancellationToken cancellationToken)
    {
        var group = await groups.GetAsync(command.Id, cancellationToken);
        if (group is null)
        {
            return ModifierErrors.NotFound();
        }

        var version = group.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        var before = ModifierGroupDto.From(group);
        if (command.Options is not null)
        {
            var consumption = await CheckConsumptionAsync(command.Options, cancellationToken);
            if (consumption.IsFailure)
            {
                return consumption.Error;
            }
        }

        var changed = group.Update(command.Name, command.MinSelect, command.MaxSelect);
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        var fields = changed.Value.ToList();
        if (command.Options is not null)
        {
            var replaced = group.ReplaceOptions(command.Options);
            if (replaced.IsFailure)
            {
                return replaced.Error;
            }

            if (replaced.Value.HasChanges)
            {
                fields.Add("options");
                groups.AddOptions(replaced.Value.Added);
            }
        }

        var satisfiable = group.CheckSatisfiable();
        if (satisfiable.IsFailure)
        {
            return satisfiable.Error;
        }

        if (fields.Count > 0)
        {
            unitOfWork.SetExpectedVersion(group, command.ExpectedVersion);
            unitOfWork.Touch(group);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await groups.TouchProductsAsync(group.Id, clock.UtcNow, cancellationToken);
        }

        var dto = ModifierGroupDto.From(group);
        if (fields.Count > 0)
        {
            await audit.RecordAsync(new AuditEntry("catalog.modifier_group.updated", "modifier_group", group.Id.ToString(), Before: before, After: dto), cancellationToken);
            await events.PublishAsync(new ModifierGroupUpdated(group.Id, group.Name, fields), cancellationToken: cancellationToken);
        }

        return dto;
    }

    /// <inheritdoc />
    public async Task<Result<ModifierGroupDto>> Handle(ArchiveModifierGroupCommand command, CancellationToken cancellationToken)
    {
        var group = await groups.GetAsync(command.Id, cancellationToken);
        if (group is null)
        {
            return ModifierErrors.NotFound();
        }

        if (group.Archive())
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await groups.TouchProductsAsync(group.Id, clock.UtcNow, cancellationToken);
            await audit.RecordAsync(new AuditEntry("catalog.modifier_group.archived", "modifier_group", group.Id.ToString(), After: new { group.Name, status = group.Status }), cancellationToken);
            await events.PublishAsync(new ModifierGroupArchived(group.Id, group.Name), cancellationToken: cancellationToken);
        }

        return ModifierGroupDto.From(group);
    }

    /// <inheritdoc />
    public async Task<Result<ModifierGroupDto>> Handle(RestoreModifierGroupCommand command, CancellationToken cancellationToken)
    {
        var group = await groups.GetAsync(command.Id, cancellationToken);
        if (group is null)
        {
            return ModifierErrors.NotFound();
        }

        if (group.Restore())
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await groups.TouchProductsAsync(group.Id, clock.UtcNow, cancellationToken);
            await audit.RecordAsync(new AuditEntry("catalog.modifier_group.restored", "modifier_group", group.Id.ToString(), After: new { group.Name, status = group.Status }), cancellationToken);
            await events.PublishAsync(new ModifierGroupUpdated(group.Id, group.Name, ["status"]), cancellationToken: cancellationToken);
        }

        return ModifierGroupDto.From(group);
    }

    /// <inheritdoc />
    public async Task<Result<ProductDto>> Handle(SetProductModifierGroupsCommand command, CancellationToken cancellationToken)
    {
        if (!await products.LockAsync(command.ProductId, cancellationToken))
        {
            return ProductErrors.NotFound();
        }

        var product = (await products.GetAsync(command.ProductId, cancellationToken))!;
        var version = product.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        var requested = command.GroupIds ?? [];
        if (requested.Count > ModifierGroup.MaxGroupsPerProduct)
        {
            return ModifierErrors.TooManyGroups();
        }

        var seen = new HashSet<Guid>();
        for (var i = 0; i < requested.Count; i++)
        {
            if (!seen.Add(requested[i]))
            {
                return ModifierErrors.InvalidGroupId(i, "is listed twice", "duplicate");
            }
        }

        var found = (await groups.GetManyAsync(requested, cancellationToken)).ToDictionary(group => group.Id);
        for (var i = 0; i < requested.Count; i++)
        {
            if (!found.TryGetValue(requested[i], out var group))
            {
                return ModifierErrors.InvalidGroupId(i, "is not a modifier group", "unknown_group");
            }

            if (group.Status != ItemStatus.Active)
            {
                return ModifierErrors.GroupInactive(group.Name);
            }
        }

        if (requested.Count > 0 && await groups.IsProductConsumedAsync(product.Id, cancellationToken))
        {
            return ModifierErrors.ProductIsConsumed();
        }

        var current = await groups.GetAssignmentsAsync(product.Id, cancellationToken);
        var before = current.OrderBy(item => item.SortOrder).Select(item => item.GroupId).ToList();
        if (before.SequenceEqual(requested))
        {
            return (await queries.GetAsync(product.Id, cancellationToken))!;
        }

        groups.RemoveAssignments(current.Where(item => !seen.Contains(item.GroupId)));
        var added = new List<ProductModifierGroup>();
        for (var i = 0; i < requested.Count; i++)
        {
            if (current.FirstOrDefault(item => item.GroupId == requested[i]) is { } existing)
            {
                existing.SortOrder = i + 1;
            }
            else
            {
                added.Add(new ProductModifierGroup(product.Id, requested[i], i + 1));
            }
        }

        groups.AddAssignments(added);
        unitOfWork.SetExpectedVersion(product, command.ExpectedVersion);
        unitOfWork.Touch(product);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var dto = (await queries.GetAsync(product.Id, cancellationToken))!;
        await audit.RecordAsync(new AuditEntry("catalog.product.modifier_groups_set", "product", product.Id.ToString(), Before: new { group_ids = before }, After: new { group_ids = requested }), cancellationToken);
        await events.PublishAsync(new ProductUpdated(product.Id, dto.Variant.Id, ["modifier_groups"], "api"), cancellationToken: cancellationToken);
        return dto;
    }

    private async Task<Result> CheckConsumptionAsync(IReadOnlyList<ModifierOptionInput> options, CancellationToken cancellationToken)
    {
        var ids = options.Where(option => option.ConsumesVariantId is not null).Select(option => option.ConsumesVariantId!.Value).Distinct().ToList();
        if (ids.Count == 0)
        {
            return Result.Success();
        }

        var variants = await groups.GetConsumableVariantsAsync(ids, cancellationToken);
        for (var i = 0; i < options.Count; i++)
        {
            if (options[i].ConsumesVariantId is not { } id)
            {
                continue;
            }

            var field = $"options[{i}].consumes_variant_id";
            if (!variants.TryGetValue(id, out var variant))
            {
                return ModifierErrors.ConsumptionInvalid(field, "the variant does not exist");
            }

            if (!variant.TrackStock)
            {
                return ModifierErrors.ConsumptionInvalid(field, "the variant must track stock");
            }

            if (variant.ProductHasModifierGroups)
            {
                return ModifierErrors.ConsumptionInvalid(field, "the variant belongs to a product with modifier groups");
            }
        }

        return Result.Success();
    }
}
