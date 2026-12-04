// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>An option axis of a product (Talla, Color...) with its ordered values.</summary>
public sealed class ProductOption : VersionedEntity<Guid>
{
    private readonly List<ProductOptionValue> _values = [];

    /// <summary>Required by Entity Framework Core.</summary>
    private ProductOption()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ProductOption" /> class.</summary>
    /// <param name="productId">The product.</param>
    /// <param name="position">The position of the axis, 1 to 3.</param>
    /// <param name="name">The name of the axis.</param>
    internal ProductOption(Guid productId, int position, string name)
    {
        Id = Guid.CreateVersion7();
        ProductId = productId;
        Position = position;
        Name = name;
    }

    /// <summary>Gets the product.</summary>
    public Guid ProductId { get; private set; }

    /// <summary>Gets the position of the axis among the options of the product, 1 to 3.</summary>
    public int Position { get; private set; }

    /// <summary>Gets the name of the axis, 1 to 30 characters.</summary>
    public string Name { get; internal set; } = string.Empty;

    /// <summary>Gets the values of the option, as stored.</summary>
    public IReadOnlyList<ProductOptionValue> Values => _values;

    internal ProductOptionValue AddValue(string value, int sortOrder)
    {
        var created = new ProductOptionValue(Id, value, sortOrder);
        _values.Add(created);
        return created;
    }

    internal void RemoveValue(ProductOptionValue value) => _values.Remove(value);
}
