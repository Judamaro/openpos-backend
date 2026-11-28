// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>Node of the category tree (up to four levels, CAT-01 RN-7).</summary>
public sealed class Category : AggregateRoot<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private Category()
    {
    }

    /// <summary>Gets the parent category, or null for a root.</summary>
    public Guid? ParentId { get; private set; }

    /// <summary>Gets the name, 1 to 100 characters.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the prefix of the SKUs generated for the products of this category.</summary>
    public string CodePrefix { get; private set; } = string.Empty;

    /// <summary>Gets the tax profile the category assigns to its products, or null to inherit.</summary>
    public Guid? TaxProfileId { get; private set; }

    /// <summary>Gets the position among its siblings.</summary>
    public int SortOrder { get; private set; }

    /// <summary>Gets the display color, at most 20 characters.</summary>
    public string? Color { get; private set; }

    /// <summary>Gets the lifecycle status.</summary>
    public ItemStatus Status { get; private set; } = ItemStatus.Active;

    /// <summary>Gets the instant the category was soft-deleted, or null while it is live.</summary>
    public DateTimeOffset? DeletedAt { get; private set; }

    /// <summary>Creates a category, validating every field.</summary>
    /// <param name="name">The name.</param>
    /// <param name="parentId">The parent category, or null for a root.</param>
    /// <param name="codePrefix">The SKU prefix; derived from the name when blank.</param>
    /// <param name="taxProfileId">The tax profile, or null to inherit.</param>
    /// <param name="sortOrder">The position among its siblings.</param>
    /// <param name="color">The display color.</param>
    /// <param name="id">A client-supplied id, or null to generate one.</param>
    /// <returns>The category, or the validation error.</returns>
    public static Result<Category> Create(string name, Guid? parentId, string? codePrefix, Guid? taxProfileId, int sortOrder, string? color, Guid? id = null)
    {
        var category = new Category { Id = id ?? Guid.CreateVersion7() };
        Result<IReadOnlyList<string>> applied = category.Apply(new CategoryPatch(
            name,
            Patchable<Guid?>.Of(parentId),
            string.IsNullOrWhiteSpace(codePrefix) ? Domain.CodePrefix.FromName(name ?? string.Empty) : codePrefix,
            Patchable<Guid?>.Of(taxProfileId),
            sortOrder,
            Patchable<string?>.Of(color)));
        return applied.IsFailure ? applied.Error : category;
    }

    /// <summary>Applies the patch.</summary>
    /// <param name="patch">The fields to change.</param>
    /// <returns>The names of the fields that changed, or the validation error.</returns>
    public Result<IReadOnlyList<string>> Update(CategoryPatch patch) => Apply(patch);

    /// <summary>Marks the category as deleted.</summary>
    /// <param name="now">The deletion instant.</param>
    public void SoftDelete(DateTimeOffset now) => DeletedAt = now;

    private static void Set<T>(List<string> changed, string field, T current, T next, Action<T> assign)
    {
        if (!EqualityComparer<T>.Default.Equals(current, next))
        {
            assign(next);
            changed.Add(field);
        }
    }

    private Result<IReadOnlyList<string>> Apply(CategoryPatch patch)
    {
        var name = patch.Name is null ? Name : patch.Name.Trim();
        if (name.Length is 0 or > 100)
        {
            return CategoryErrors.InvalidName();
        }

        var prefix = patch.CodePrefix is null ? CodePrefix : Domain.CodePrefix.Normalize(patch.CodePrefix);
        if (prefix.Length == 0)
        {
            return CategoryErrors.InvalidCodePrefix();
        }

        var color = patch.Color.IsSet ? (string.IsNullOrWhiteSpace(patch.Color.Value) ? null : patch.Color.Value!.Trim()) : Color;
        if (color is { Length: > 20 })
        {
            return CategoryErrors.ColorTooLong();
        }

        var changed = new List<string>();
        Set(changed, "name", Name, name, value => Name = value);
        Set(changed, "code_prefix", CodePrefix, prefix, value => CodePrefix = value);
        Set(changed, "parent_id", ParentId, patch.ParentId.IsSet ? patch.ParentId.Value : ParentId, value => ParentId = value);
        Set(changed, "tax_profile_id", TaxProfileId, patch.TaxProfileId.IsSet ? patch.TaxProfileId.Value : TaxProfileId, value => TaxProfileId = value);
        Set(changed, "sort_order", SortOrder, patch.SortOrder ?? SortOrder, value => SortOrder = value);
        Set(changed, "color", Color, color, value => Color = value);
        Set(changed, "status", Status, patch.Status ?? Status, value => Status = value);
        return changed;
    }
}
