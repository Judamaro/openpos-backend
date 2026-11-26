// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Modules.Catalog.Application.Abstractions;
using OpenPos.Modules.Catalog.Domain;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.Time;

namespace OpenPos.Modules.Catalog.Application.Categories;

public sealed record CategoryDto(Guid Id, Guid? ParentId, string Name, string CodePrefix, Guid? TaxProfileId, int SortOrder, string? Color, ItemStatus Status, int Depth, int Version) : IVersioned
{
    public static CategoryDto From(Category c, int depth) => new(c.Id, c.ParentId, c.Name, c.CodePrefix, c.TaxProfileId, c.SortOrder, c.Color, c.Status, depth, c.Version);
}

public sealed record ListCategoriesQuery : IQuery<IReadOnlyList<CategoryDto>>;

public sealed record GetCategoryQuery(Guid Id) : IQuery<CategoryDto>;

public sealed record CreateCategoryCommand(Guid? Id, string Name, Guid? ParentId, string? CodePrefix, Guid? TaxProfileId, int? SortOrder, string? Color) : ICommand<CategoryDto>;

public sealed record UpdateCategoryCommand(Guid Id, int ExpectedVersion, CategoryPatch Patch) : ICommand<CategoryDto>;

public sealed record DeleteCategoryCommand(Guid Id) : ICommand;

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
    public async Task<Result<IReadOnlyList<CategoryDto>>> Handle(ListCategoriesQuery query, CancellationToken cancellationToken)
    {
        var all = await categories.ListAsync(cancellationToken);
        var tree = new CategoryTree(all.Select(c => new CategoryRef(c.Id, c.ParentId, c.Name)));
        return Result<IReadOnlyList<CategoryDto>>.Success(all.OrderBy(c => c.SortOrder).ThenBy(c => c.Name).Select(c => CategoryDto.From(c, tree.DepthOf(c.Id))).ToList());
    }

    public async Task<Result<CategoryDto>> Handle(GetCategoryQuery query, CancellationToken cancellationToken)
    {
        var tree = await LoadTree(cancellationToken);
        return await categories.GetAsync(query.Id, cancellationToken) is { } c ? CategoryDto.From(c, tree.DepthOf(c.Id)) : Error.NotFound("Category not found");
    }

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
            return Error.Validation("tax_profile_id", "the tax profile does not exist or is inactive", "unknown_tax_profile");
        }

        var created = Category.Create(command.Name, command.ParentId, command.CodePrefix, command.TaxProfileId, command.SortOrder ?? 0, command.Color, command.Id);
        if (created.IsFailure)
        {
            return created.Error;
        }

        categories.Add(created.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var dto = CategoryDto.From(created.Value, (command.ParentId is { } p ? tree.DepthOf(p) : 0) + 1);
        await audit.RecordAsync(new AuditEntry("catalog.category.created", "category", dto.Id.ToString(), After: dto), cancellationToken);
        return dto;
    }

    public async Task<Result<CategoryDto>> Handle(UpdateCategoryCommand command, CancellationToken cancellationToken)
    {
        var category = await categories.GetAsync(command.Id, cancellationToken);
        if (category is null)
        {
            return Error.NotFound("Category not found");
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
            return Error.Validation("tax_profile_id", "the tax profile does not exist or is inactive", "unknown_tax_profile");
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

    public async Task<Result<Unit>> Handle(DeleteCategoryCommand command, CancellationToken cancellationToken)
    {
        var category = await categories.GetAsync(command.Id, cancellationToken);
        if (category is null)
        {
            return Error.NotFound("Category not found");
        }

        if (await categories.HasChildrenAsync(category.Id, cancellationToken) || await categories.HasActiveProductsAsync(category.Id, cancellationToken))
        {
            return Error.From(ErrorCodes.CategoryNotEmpty, detail: "The category has subcategories or active products");
        }

        category.SoftDelete(clock.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("catalog.category.deleted", "category", category.Id.ToString(), Before: new { category.Name }), cancellationToken);
        return Unit.Value;
    }

    private async Task<CategoryTree> LoadTree(CancellationToken cancellationToken) =>
        new((await categories.ListAsync(cancellationToken)).Select(c => new CategoryRef(c.Id, c.ParentId, c.Name)));
}
