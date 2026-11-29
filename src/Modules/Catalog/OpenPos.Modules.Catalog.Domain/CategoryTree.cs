// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>In-memory view of the category tree with the structural rules: depth up to 4, no cycles.</summary>
/// <param name="categories">The categories of the business.</param>
public sealed class CategoryTree(IEnumerable<CategoryRef> categories)
{
    /// <summary>Maximum number of levels of the tree.</summary>
    public const int MaxDepth = 4;

    private readonly Dictionary<Guid, CategoryRef> _byId = categories.ToDictionary(category => category.Id);

    /// <summary>Tells whether the category is part of the tree.</summary>
    /// <param name="id">The category id.</param>
    /// <returns>True when the category exists in the tree.</returns>
    public bool Contains(Guid id) => _byId.ContainsKey(id);

    /// <summary>Level of a category: roots are 1.</summary>
    /// <param name="id">The category id.</param>
    /// <returns>The level of the category.</returns>
    public int DepthOf(Guid id) => ChainOf(id).Count;

    /// <summary>The category, its parent, and so on up to the root.</summary>
    /// <param name="id">The category id.</param>
    /// <returns>The ids from the category up to the root.</returns>
    public IReadOnlyList<Guid> ChainOf(Guid id)
    {
        var chain = new List<Guid>();
        Guid? current = id;
        while (current is { } currentId && _byId.TryGetValue(currentId, out var node) && !chain.Contains(currentId))
        {
            chain.Add(currentId);
            current = node.ParentId;
        }

        return chain;
    }

    /// <summary>1 for a leaf; the number of levels of the subtree rooted at <paramref name="id"/>.</summary>
    /// <param name="id">The root of the subtree.</param>
    /// <returns>The height of the subtree.</returns>
    public int SubtreeHeight(Guid id)
    {
        var children = _byId.Values.Where(category => category.ParentId == id).Select(category => category.Id).ToList();
        return 1 + (children.Count == 0 ? 0 : children.Max(SubtreeHeight));
    }

    /// <summary>Validates attaching <paramref name="moving"/> (null for a new category) under <paramref name="newParent"/>.</summary>
    /// <param name="moving">The category being moved, or null when a new one is created.</param>
    /// <param name="newParent">The new parent, or null for a root.</param>
    /// <returns>Success, or the reason the attachment is not allowed.</returns>
    public Result CheckAttach(Guid? moving, Guid? newParent)
    {
        if (newParent is { } parent && !_byId.ContainsKey(parent))
        {
            return CategoryErrors.UnknownParent();
        }

        if (moving is { } movingId && newParent is { } targetId && ChainOf(targetId).Contains(movingId))
        {
            return CategoryErrors.Cycle();
        }

        var parentDepth = newParent is { } parentId ? DepthOf(parentId) : 0;
        var height = moving is { } subtreeRoot && _byId.ContainsKey(subtreeRoot) ? SubtreeHeight(subtreeRoot) : 1;
        return parentDepth + height > MaxDepth
            ? CategoryErrors.DepthExceeded(MaxDepth)
            : Result.Success();
    }

    /// <summary>"Bebidas &gt; Gaseosas".</summary>
    /// <param name="id">The category id.</param>
    /// <returns>The names from the root down to the category, separated by <c> &gt; </c>.</returns>
    public string PathOf(Guid id) => string.Join(" > ", ChainOf(id).Reverse().Select(chainId => _byId[chainId].Name));

    /// <summary>Finds a category by its names from the root, case-insensitively; returns the deepest match and how many segments matched.</summary>
    /// <param name="segments">The names from the root downwards.</param>
    /// <returns>The deepest category found, and the number of segments that matched.</returns>
    public (Guid? Id, int Matched) Resolve(IReadOnlyList<string> segments)
    {
        Guid? parent = null;
        var matched = 0;
        foreach (var segment in segments)
        {
            var next = _byId.Values.FirstOrDefault(category => category.ParentId == parent && string.Equals(category.Name, segment, StringComparison.OrdinalIgnoreCase));
            if (next is null)
            {
                break;
            }

            parent = next.Id;
            matched++;
        }

        return (parent, matched);
    }

    /// <summary>Adds (or replaces) a category in the tree.</summary>
    /// <param name="category">The category to add.</param>
    public void Add(CategoryRef category) => _byId[category.Id] = category;
}
