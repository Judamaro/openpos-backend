// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Categories;

/// <summary>A category as the API returns it.</summary>
/// <param name="Id">The category.</param>
/// <param name="ParentId">The parent category, or null for a root.</param>
/// <param name="Name">The name.</param>
/// <param name="CodePrefix">The prefix of the SKUs generated for its products.</param>
/// <param name="TaxProfileId">The tax profile, or null to inherit.</param>
/// <param name="SortOrder">The position among its siblings.</param>
/// <param name="Color">The display color, or null.</param>
/// <param name="Status">The lifecycle status.</param>
/// <param name="Depth">The level in the tree, starting at 1.</param>
/// <param name="Version">The version (ETag).</param>
public sealed record CategoryDto(Guid Id, Guid? ParentId, string Name, string CodePrefix, Guid? TaxProfileId, int SortOrder, string? Color, ItemStatus Status, int Depth, int Version) : IVersioned
{
    /// <summary>Maps a category.</summary>
    /// <param name="category">The category.</param>
    /// <param name="depth">The level of the category in the tree.</param>
    /// <returns>The DTO.</returns>
    public static CategoryDto From(Category category, int depth) =>
        new(category.Id, category.ParentId, category.Name, category.CodePrefix, category.TaxProfileId, category.SortOrder, category.Color, category.Status, depth, category.Version);
}

/// <summary>Lists the categories of the tree.</summary>
public sealed record ListCategoriesQuery : IQuery<IReadOnlyList<CategoryDto>>;

/// <summary>Gets a category.</summary>
/// <param name="Id">The category.</param>
public sealed record GetCategoryQuery(Guid Id) : IQuery<CategoryDto>;

/// <summary>Creates a category.</summary>
/// <param name="Id">A client-supplied id, or null to generate one.</param>
/// <param name="Name">The name.</param>
/// <param name="ParentId">The parent category, or null for a root.</param>
/// <param name="CodePrefix">The SKU prefix; derived from the name when blank.</param>
/// <param name="TaxProfileId">The tax profile, or null to inherit.</param>
/// <param name="SortOrder">The position among its siblings; 0 when null.</param>
/// <param name="Color">The display color, or null.</param>
public sealed record CreateCategoryCommand([property: ClientGeneratedId] Guid? Id, string Name, Guid? ParentId, string? CodePrefix, Guid? TaxProfileId, int? SortOrder, string? Color) : ICommand<CategoryDto>;

/// <summary>Updates a category.</summary>
/// <param name="Id">The category.</param>
/// <param name="ExpectedVersion">The version the client saw (<c>If-Match</c>).</param>
/// <param name="Patch">The fields to change.</param>
public sealed record UpdateCategoryCommand(Guid Id, int ExpectedVersion, CategoryPatch Patch) : ICommand<CategoryDto>;

/// <summary>Deletes a category that has no subcategories or active products.</summary>
/// <param name="Id">The category.</param>
public sealed record DeleteCategoryCommand(Guid Id) : ICommand;

/// <summary>Handles the category queries and commands (CAT-01).</summary>
/// <param name="categories">The category repository.</param>
/// <param name="taxProfiles">The tax profile repository.</param>
/// <param name="unitOfWork">The unit of work.</param>
/// <param name="clock">The clock.</param>
/// <param name="audit">The audit log.</param>
internal sealed class CategoryHandlers(
    ICategoryRepository categories,
    ITaxProfileRepository taxProfiles,
    ICatalogUnitOfWork unitOfWork,
    IClock clock,
    IAuditLog audit) :
    IQueryHandler<ListCategoriesQuery, IReadOnlyList<CategoryDto>>,
    IQueryHandler<GetCategoryQuery, CategoryDto>,
    ICommandHandler<CreateCategoryCommand, CategoryDto>,
    ICommandHandler<UpdateCategoryCommand, CategoryDto>,
    ICommandHandler<DeleteCategoryCommand, Unit>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<CategoryDto>>> Handle(ListCategoriesQuery query, CancellationToken cancellationToken)
    {
        var all = await categories.ListAsync(cancellationToken);
        var tree = new CategoryTree(all.Select(category => new CategoryRef(category.Id, category.ParentId, category.Name)));
        return Result<IReadOnlyList<CategoryDto>>.Success(all.OrderBy(category => category.SortOrder).ThenBy(category => category.Name).Select(category => CategoryDto.From(category, tree.DepthOf(category.Id))).ToList());
    }

    /// <inheritdoc />
    public async Task<Result<CategoryDto>> Handle(GetCategoryQuery query, CancellationToken cancellationToken)
    {
        var tree = await LoadTree(cancellationToken);
        return await categories.GetAsync(query.Id, cancellationToken) is { } category ? CategoryDto.From(category, tree.DepthOf(category.Id)) : CategoryErrors.NotFound();
    }

    /// <inheritdoc />
    public async Task<Result<CategoryDto>> Handle(CreateCategoryCommand command, CancellationToken cancellationToken)
    {
        var tree = await LoadTree(cancellationToken);
        var attach = tree.CheckAttach(null, command.ParentId);
        if (attach.IsFailure)
        {
            return attach.Error;
        }

        if (command.TaxProfileId is { } profile && !await taxProfiles.IsActiveAsync(profile, cancellationToken))
        {
            return TaxProfileErrors.UnknownProfile();
        }

        var created = Category.Create(command.Name, command.ParentId, command.CodePrefix, command.TaxProfileId, command.SortOrder ?? 0, command.Color, command.Id);
        if (created.IsFailure)
        {
            return created.Error;
        }

        categories.Add(created.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var dto = CategoryDto.From(created.Value, (command.ParentId is { } parentId ? tree.DepthOf(parentId) : 0) + 1);
        await audit.RecordAsync(new AuditEntry("catalog.category.created", "category", dto.Id.ToString(), After: dto), cancellationToken);
        return dto;
    }

    /// <inheritdoc />
    public async Task<Result<CategoryDto>> Handle(UpdateCategoryCommand command, CancellationToken cancellationToken)
    {
        var category = await categories.GetAsync(command.Id, cancellationToken);
        if (category is null)
        {
            return CategoryErrors.NotFound();
        }

        var version = category.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        var tree = await LoadTree(cancellationToken);
        if (command.Patch.ParentId.IsSet)
        {
            var attach = tree.CheckAttach(category.Id, command.Patch.ParentId.Value);
            if (attach.IsFailure)
            {
                return attach.Error;
            }
        }

        if (command.Patch.TaxProfileId is { IsSet: true, Value: { } profile } && !await taxProfiles.IsActiveAsync(profile, cancellationToken))
        {
            return TaxProfileErrors.UnknownProfile();
        }

        var before = CategoryDto.From(category, tree.DepthOf(category.Id));
        var changed = category.Update(command.Patch);
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        if (changed.Value.Count > 0)
        {
            unitOfWork.SetExpectedVersion(category, command.ExpectedVersion);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        tree = await LoadTree(cancellationToken);
        var dto = CategoryDto.From(category, tree.DepthOf(category.Id));
        if (changed.Value.Count > 0)
        {
            await audit.RecordAsync(new AuditEntry("catalog.category.updated", "category", dto.Id.ToString(), Before: before, After: dto), cancellationToken);
        }

        return dto;
    }

    /// <inheritdoc />
    public async Task<Result<Unit>> Handle(DeleteCategoryCommand command, CancellationToken cancellationToken)
    {
        var category = await categories.GetAsync(command.Id, cancellationToken);
        if (category is null)
        {
            return CategoryErrors.NotFound();
        }

        if (await categories.HasChildrenAsync(category.Id, cancellationToken) || await categories.HasActiveProductsAsync(category.Id, cancellationToken))
        {
            return CategoryErrors.NotEmpty();
        }

        category.SoftDelete(clock.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("catalog.category.deleted", "category", category.Id.ToString(), Before: new { category.Name }), cancellationToken);
        return Unit.Value;
    }

    private async Task<CategoryTree> LoadTree(CancellationToken cancellationToken) =>
        new((await categories.ListAsync(cancellationToken)).Select(category => new CategoryRef(category.Id, category.ParentId, category.Name)));
}
