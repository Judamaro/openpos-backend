// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Globalization;
using System.Text;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>Lifecycle of categories, products and variants.</summary>
public enum ItemStatus
{
    Active,
    Archived,
}

/// <summary>Normalization of category SKU prefixes (the <c>BEB</c> of <c>BEB-0042</c>).</summary>
public static class CodePrefix
{
    public const int MaxLength = 8;

    /// <summary>Upper-case ASCII letters and digits only; empty when nothing usable remains.</summary>
    public static string Normalize(string? raw)
    {
        var builder = new StringBuilder();
        foreach (var c in (raw ?? string.Empty).Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsAsciiLetterOrDigit(c))
            {
                builder.Append(char.ToUpperInvariant(c));
            }
        }

        return builder.Length > MaxLength ? builder.ToString(0, MaxLength) : builder.ToString();
    }

    /// <summary>Default prefix: the first three letters of the name ("Bebidas" gives BEB); CAT when the name has none.</summary>
    public static string FromName(string name)
    {
        var letters = new string(Normalize(name).Where(char.IsAsciiLetter).ToArray());
        return letters.Length == 0 ? "CAT" : letters[..Math.Min(3, letters.Length)];
    }
}

/// <summary>Generated SKUs: <c>&lt;prefix&gt;-&lt;4-digit sequence&gt;</c>.</summary>
public static class SkuFormat
{
    public const string DefaultPrefix = "GEN";

    public static string Format(string prefix, long sequence) =>
        $"{(string.IsNullOrEmpty(prefix) ? DefaultPrefix : prefix)}-{sequence.ToString("D4", CultureInfo.InvariantCulture)}";
}

public sealed record CategoryPatch(
    string? Name = null,
    Patchable<Guid?> ParentId = default,
    string? CodePrefix = null,
    Patchable<Guid?> TaxProfileId = default,
    int? SortOrder = null,
    Patchable<string?> Color = default,
    ItemStatus? Status = null);

/// <summary>Node of the category tree (up to four levels, CAT-01 RN-7).</summary>
public sealed class Category : AggregateRoot<Guid>
{
    private Category()
    {
    }

    public Guid? ParentId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string CodePrefix { get; private set; } = string.Empty;

    public Guid? TaxProfileId { get; private set; }

    public int SortOrder { get; private set; }

    public string? Color { get; private set; }

    public ItemStatus Status { get; private set; } = ItemStatus.Active;

    public DateTimeOffset? DeletedAt { get; private set; }

    public static Result<Category> Create(string name, Guid? parentId, string? codePrefix, Guid? taxProfileId, int sortOrder, string? color, Guid? id = null)
    {
        var category = new Category { Id = id ?? Guid.CreateVersion7() };
        var applied = category.Apply(new CategoryPatch(
            name,
            Patchable<Guid?>.Of(parentId),
            string.IsNullOrWhiteSpace(codePrefix) ? Domain.CodePrefix.FromName(name ?? string.Empty) : codePrefix,
            Patchable<Guid?>.Of(taxProfileId),
            sortOrder,
            Patchable<string?>.Of(color)));
        return applied.IsFailure ? applied.Error : category;
    }

    public Result<IReadOnlyList<string>> Update(CategoryPatch patch) => Apply(patch);

    public void SoftDelete(DateTimeOffset now) => DeletedAt = now;

    private Result<IReadOnlyList<string>> Apply(CategoryPatch patch)
    {
        var name = patch.Name is null ? Name : patch.Name.Trim();
        if (name.Length is 0 or > 100)
        {
            return Error.Validation("name", "must be 1 to 100 characters");
        }

        var prefix = patch.CodePrefix is null ? CodePrefix : Domain.CodePrefix.Normalize(patch.CodePrefix);
        if (prefix.Length == 0)
        {
            return Error.Validation("code_prefix", "must contain 1 to 8 letters or digits");
        }

        var color = patch.Color.IsSet ? (string.IsNullOrWhiteSpace(patch.Color.Value) ? null : patch.Color.Value!.Trim()) : Color;
        if (color is { Length: > 20 })
        {
            return Error.Validation("color", "must be at most 20 characters");
        }

        var changed = new List<string>();
        Set(changed, "name", Name, name, v => Name = v);
        Set(changed, "code_prefix", CodePrefix, prefix, v => CodePrefix = v);
        Set(changed, "parent_id", ParentId, patch.ParentId.IsSet ? patch.ParentId.Value : ParentId, v => ParentId = v);
        Set(changed, "tax_profile_id", TaxProfileId, patch.TaxProfileId.IsSet ? patch.TaxProfileId.Value : TaxProfileId, v => TaxProfileId = v);
        Set(changed, "sort_order", SortOrder, patch.SortOrder ?? SortOrder, v => SortOrder = v);
        Set(changed, "color", Color, color, v => Color = v);
        Set(changed, "status", Status, patch.Status ?? Status, v => Status = v);
        return changed;
    }

    private static void Set<T>(List<string> changed, string field, T current, T next, Action<T> assign)
    {
        if (!EqualityComparer<T>.Default.Equals(current, next))
        {
            assign(next);
            changed.Add(field);
        }
    }
}

public sealed record CategoryRef(Guid Id, Guid? ParentId, string Name);

/// <summary>In-memory view of the category tree with the structural rules: depth up to 4, no cycles.</summary>
public sealed class CategoryTree
{
    public const int MaxDepth = 4;

    private readonly Dictionary<Guid, CategoryRef> _byId;

    public CategoryTree(IEnumerable<CategoryRef> categories) => _byId = categories.ToDictionary(c => c.Id);

    public bool Contains(Guid id) => _byId.ContainsKey(id);

    /// <summary>Level of a category: roots are 1.</summary>
    public int DepthOf(Guid id) => ChainOf(id).Count;

    /// <summary>The category, its parent, and so on up to the root.</summary>
    public IReadOnlyList<Guid> ChainOf(Guid id)
    {
        var chain = new List<Guid>();
        Guid? current = id;
        while (current is { } c && _byId.TryGetValue(c, out var node) && !chain.Contains(c))
        {
            chain.Add(c);
            current = node.ParentId;
        }

        return chain;
    }

    /// <summary>1 for a leaf; the number of levels of the subtree rooted at <paramref name="id"/>.</summary>
    public int SubtreeHeight(Guid id)
    {
        var children = _byId.Values.Where(c => c.ParentId == id).Select(c => c.Id).ToList();
        return 1 + (children.Count == 0 ? 0 : children.Max(SubtreeHeight));
    }

    /// <summary>Validates attaching <paramref name="moving"/> (null for a new category) under <paramref name="newParent"/>.</summary>
    public Result CheckAttach(Guid? moving, Guid? newParent)
    {
        if (newParent is { } parent && !_byId.ContainsKey(parent))
        {
            return Error.Validation("parent_id", "the parent category does not exist", "unknown_parent");
        }

        if (moving is { } self && newParent is { } p && ChainOf(p).Contains(self))
        {
            return Error.Validation("parent_id", "a category cannot be moved under itself or its descendants", "category_cycle");
        }

        var parentDepth = newParent is { } pd ? DepthOf(pd) : 0;
        var height = moving is { } m && _byId.ContainsKey(m) ? SubtreeHeight(m) : 1;
        return parentDepth + height > MaxDepth
            ? Error.From(ErrorCodes.CategoryDepthExceeded, detail: $"Categories can have at most {MaxDepth} levels")
            : Result.Success();
    }

    /// <summary>"Bebidas &gt; Gaseosas".</summary>
    public string PathOf(Guid id) => string.Join(" > ", ChainOf(id).Reverse().Select(c => _byId[c].Name));

    /// <summary>Finds a category by its names from the root, case-insensitively; returns the deepest match and how many segments matched.</summary>
    public (Guid? Id, int Matched) Resolve(IReadOnlyList<string> segments)
    {
        Guid? parent = null;
        var matched = 0;
        foreach (var segment in segments)
        {
            var next = _byId.Values.FirstOrDefault(c => c.ParentId == parent && string.Equals(c.Name, segment, StringComparison.OrdinalIgnoreCase));
            if (next is null)
            {
                break;
            }

            parent = next.Id;
            matched++;
        }

        return (parent, matched);
    }

    public void Add(CategoryRef category) => _byId[category.Id] = category;
}
