// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>An option of a modifier group as the client sends it.</summary>
/// <param name="Id">The id of an existing option, or null for a new one.</param>
/// <param name="Name">The name.</param>
/// <param name="PriceDelta">The amount added to the price.</param>
/// <param name="ConsumesVariantId">The variant whose stock is consumed, or null.</param>
/// <param name="ConsumesQuantity">The quantity consumed per unit of the parent line, or null.</param>
/// <param name="SortOrder">The position; the position in the list when null.</param>
public sealed record ModifierOptionInput(Guid? Id, string Name, decimal PriceDelta, Guid? ConsumesVariantId, decimal? ConsumesQuantity, int? SortOrder);

/// <summary>What a replacement of the options of a group did, for the persistence layer to apply.</summary>
public sealed class ModifierOptionsChange
{
    /// <summary>Gets the options created by the change.</summary>
    public List<ModifierOption> Added { get; } = [];

    /// <summary>Gets a value indicating whether an existing option was updated or archived.</summary>
    public bool Modified { get; set; }

    /// <summary>Gets a value indicating whether anything changed.</summary>
    public bool HasChanges => Added.Count > 0 || Modified;
}

/// <summary>A group of options the cashier picks from when selling a product (CAT-05 RN-1).</summary>
public sealed class ModifierGroup : AggregateRoot<Guid>
{
    /// <summary>The longest name of a group or an option.</summary>
    public const int MaxName = 60;

    /// <summary>The most options a group offers.</summary>
    public const int MaxOptions = 30;

    /// <summary>The most groups a product may have.</summary>
    public const int MaxGroupsPerProduct = 10;

    private readonly List<ModifierOption> _options = [];

    /// <summary>Required by Entity Framework Core.</summary>
    private ModifierGroup()
    {
    }

    /// <summary>Gets the name, 1 to 60 characters.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the least options the cashier must pick.</summary>
    public int MinSelect { get; private set; }

    /// <summary>Gets the most options the cashier may pick.</summary>
    public int MaxSelect { get; private set; }

    /// <summary>Gets the lifecycle status.</summary>
    public ItemStatus Status { get; private set; } = ItemStatus.Active;

    /// <summary>Gets the options as stored, archived ones included.</summary>
    public IReadOnlyList<ModifierOption> Options => _options;

    /// <summary>Creates a group with its options.</summary>
    /// <param name="id">A client-supplied id, or null.</param>
    /// <param name="name">The name.</param>
    /// <param name="minSelect">The least options to pick.</param>
    /// <param name="maxSelect">The most options to pick.</param>
    /// <param name="options">The options, 1 to 30.</param>
    /// <returns>The group, or the validation error.</returns>
    public static Result<ModifierGroup> Create(Guid? id, string name, int minSelect, int maxSelect, IReadOnlyList<ModifierOptionInput> options)
    {
        var group = new ModifierGroup { Id = id ?? Guid.CreateVersion7() };
        var shape = ValidateShape(name, minSelect, maxSelect);
        if (shape.IsFailure)
        {
            return shape.Error;
        }

        var replaced = group.ReplaceOptions(options);
        if (replaced.IsFailure)
        {
            return replaced.Error;
        }

        group.Name = name.Trim();
        group.MinSelect = minSelect;
        group.MaxSelect = maxSelect;
        var satisfiable = group.CheckSatisfiable();
        return satisfiable.IsFailure ? satisfiable.Error : group;
    }

    /// <summary>Applies the fields that are not null; the options are replaced separately.</summary>
    /// <param name="name">The new name, or null to keep it.</param>
    /// <param name="minSelect">The new minimum, or null to keep it.</param>
    /// <param name="maxSelect">The new maximum, or null to keep it.</param>
    /// <returns>The names of the fields that changed, or the validation error (nothing is modified when it fails).</returns>
    public Result<IReadOnlyList<string>> Update(string? name, int? minSelect, int? maxSelect)
    {
        var nextName = name ?? Name;
        var nextMin = minSelect ?? MinSelect;
        var nextMax = maxSelect ?? MaxSelect;
        var shape = ValidateShape(nextName, nextMin, nextMax);
        if (shape.IsFailure)
        {
            return shape.Error;
        }

        var changed = new List<string>();
        if (Name != nextName.Trim())
        {
            Name = nextName.Trim();
            changed.Add("name");
        }

        if (MinSelect != nextMin)
        {
            MinSelect = nextMin;
            changed.Add("min_select");
        }

        if (MaxSelect != nextMax)
        {
            MaxSelect = nextMax;
            changed.Add("max_select");
        }

        return changed;
    }

    /// <summary>Checks that the group can still be satisfied: it needs at least <see cref="MinSelect"/> active options.</summary>
    /// <returns>Success, or the validation error.</returns>
    public Result CheckSatisfiable() =>
        _options.Count(option => option.Status == ItemStatus.Active) < MinSelect
            ? Error.Validation("min_select", "is greater than the number of options", "too_few_options")
            : Result.Success();

    /// <summary>Replaces the options: those with an id are updated, the new ones are created and the absent ones are archived.</summary>
    /// <param name="requested">The options the client sent, 1 to 30; their order is their position unless they carry a sort order.</param>
    /// <returns>What changed, or the validation error (nothing is modified when it fails).</returns>
    public Result<ModifierOptionsChange> ReplaceOptions(IReadOnlyList<ModifierOptionInput> requested)
    {
        if (requested is null || requested.Count is 0 or > MaxOptions)
        {
            return Error.Validation("options", $"a group has 1 to {MaxOptions} options", "invalid_count");
        }

        var taken = new HashSet<Guid>();
        for (var i = 0; i < requested.Count; i++)
        {
            var option = requested[i];
            var name = option.Name?.Trim() ?? string.Empty;
            if (name.Length is 0 or > MaxName)
            {
                return Error.Validation($"options[{i}].name", $"must be 1 to {MaxName} characters", "invalid_name");
            }

            if (option.PriceDelta < 0 || option.PriceDelta > 999_999_999_999_999m || decimal.Round(option.PriceDelta, 4) != option.PriceDelta)
            {
                return Error.Validation($"options[{i}].price_delta", "must be 0 or more with at most 4 decimals", "invalid_price_delta");
            }

            if ((option.ConsumesVariantId is null) != (option.ConsumesQuantity is null))
            {
                return Error.Validation($"options[{i}].consumes_quantity", "consumes_variant_id and consumes_quantity go together", "incomplete_consumption");
            }

            if (option.ConsumesQuantity is { } quantity && (quantity <= 0 || quantity > 999_999_999_999m || decimal.Round(quantity, 3) != quantity))
            {
                return Error.Validation($"options[{i}].consumes_quantity", "must be greater than 0 with at most 3 decimals", "invalid_quantity");
            }

            if (option.Id is { } id)
            {
                if (_options.All(existing => existing.Id != id))
                {
                    return Error.Validation($"options[{i}].id", "is not an option of the group", "unknown_option");
                }

                if (!taken.Add(id))
                {
                    return Error.Validation($"options[{i}].id", "is listed twice", "duplicate");
                }
            }
        }

        var change = new ModifierOptionsChange();
        for (var i = 0; i < requested.Count; i++)
        {
            var sort = requested[i].SortOrder ?? i + 1;
            if (requested[i].Id is { } id)
            {
                change.Modified |= _options.Single(existing => existing.Id == id).Apply(requested[i], sort);
                continue;
            }

            var created = new ModifierOption(Id, requested[i], sort);
            _options.Add(created);
            change.Added.Add(created);
        }

        foreach (var existing in _options.Where(option => !taken.Contains(option.Id) && !change.Added.Contains(option)))
        {
            change.Modified |= existing.Archive();
        }

        return change;
    }

    /// <summary>Archives the group; nothing happens when it is already archived.</summary>
    /// <returns>True when the status changed.</returns>
    public bool Archive()
    {
        if (Status == ItemStatus.Archived)
        {
            return false;
        }

        Status = ItemStatus.Archived;
        return true;
    }

    /// <summary>Restores an archived group; nothing happens when it is active.</summary>
    /// <returns>True when the status changed.</returns>
    public bool Restore()
    {
        if (Status == ItemStatus.Active)
        {
            return false;
        }

        Status = ItemStatus.Active;
        return true;
    }

    private static Result ValidateShape(string? name, int minSelect, int maxSelect)
    {
        var errors = new List<FieldError>();
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > MaxName)
        {
            errors.Add(new FieldError("name", "invalid_name", $"must be 1 to {MaxName} characters"));
        }

        if (minSelect < 0)
        {
            errors.Add(new FieldError("min_select", "invalid_min_select", "must be 0 or more"));
        }

        if (maxSelect < 1 || maxSelect < minSelect)
        {
            errors.Add(new FieldError("max_select", "invalid_max_select", "must be 1 or more and not less than min_select"));
        }

        return errors.Count == 0 ? Result.Success() : Error.Validation(errors);
    }
}
