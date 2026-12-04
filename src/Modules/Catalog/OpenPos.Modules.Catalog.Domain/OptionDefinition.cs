// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>A value as the client sends it in <c>PUT /products/{id}/options</c>.</summary>
/// <param name="Id">The id of an existing value, or null for a new one (an existing value with the same text is reused).</param>
/// <param name="Value">The text of the value.</param>
public sealed record OptionValueInput(Guid? Id, string Value);

/// <summary>An option axis as the client sends it; its order in the list is its position and the order of its values is their sort order.</summary>
/// <param name="Id">The id of an existing option, or null.</param>
/// <param name="Name">The name of the axis.</param>
/// <param name="Values">The values of the axis.</param>
public sealed record OptionInput(Guid? Id, string Name, IReadOnlyList<OptionValueInput> Values);

/// <summary>What a definition change did to the options of a product, for the persistence layer to apply.</summary>
public sealed class OptionsChange
{
    /// <summary>Gets the options created by the change (with their values).</summary>
    public List<ProductOption> AddedOptions { get; } = [];

    /// <summary>Gets the values added to options that already existed.</summary>
    public List<ProductOptionValue> AddedValues { get; } = [];

    /// <summary>Gets the options removed by the change.</summary>
    public List<ProductOption> RemovedOptions { get; } = [];

    /// <summary>Gets the values removed from options that stay.</summary>
    public List<ProductOptionValue> RemovedValues { get; } = [];

    /// <summary>Gets a value indicating whether the product had no options and now has some.</summary>
    public bool Defined => AddedOptions.Count > 0 && RemovedOptions.Count == 0;

    /// <summary>Gets a value indicating whether the product had options and now has none.</summary>
    public bool Cleared => RemovedOptions.Count > 0;

    /// <summary>Gets or sets a value indicating whether a name, a value text or an order changed.</summary>
    public bool Renamed { get; set; }

    /// <summary>Gets a value indicating whether anything changed.</summary>
    public bool HasChanges => Defined || Cleared || Renamed || AddedValues.Count > 0 || RemovedValues.Count > 0;
}

/// <summary>Rules of the option definition of a product (CAT-02 RN-1, RN-2).</summary>
public static class OptionDefinition
{
    /// <summary>The most options a product may have.</summary>
    public const int MaxOptions = 3;

    /// <summary>The most values an option may have.</summary>
    public const int MaxValues = 50;

    /// <summary>The longest name or value.</summary>
    public const int MaxText = 30;

    /// <summary>Applies a requested definition to the current one.</summary>
    /// <param name="productId">The product.</param>
    /// <param name="current">The current options, in position order, with their values (tracked entities, changed in place).</param>
    /// <param name="usedValueIds">The values used by a variant that is not deleted.</param>
    /// <param name="liveVariantCount">The number of variants of the product that are not deleted.</param>
    /// <param name="requested">The definition the client sent.</param>
    /// <returns>What changed, or the error (nothing is modified when it fails).</returns>
    public static Result<OptionsChange> Apply(Guid productId, IReadOnlyList<ProductOption> current, IReadOnlySet<Guid> usedValueIds, int liveVariantCount, IReadOnlyList<OptionInput> requested)
    {
        var shape = Validate(requested);
        if (shape.IsFailure)
        {
            return shape.Error;
        }

        var change = new OptionsChange();
        if (current.Count == 0)
        {
            for (var i = 0; i < requested.Count; i++)
            {
                var option = new ProductOption(productId, i + 1, requested[i].Name.Trim());
                for (var j = 0; j < requested[i].Values.Count; j++)
                {
                    option.AddValue(requested[i].Values[j].Value.Trim(), j + 1);
                }

                change.AddedOptions.Add(option);
            }

            return change;
        }

        if (requested.Count == 0)
        {
            if (liveVariantCount > 1)
            {
                return ProductErrors.OptionsLocked("the options can only be removed while the product has a single variant");
            }

            change.RemovedOptions.AddRange(current);
            return change;
        }

        if (requested.Count != current.Count)
        {
            return ProductErrors.OptionsLocked("the number of options cannot change once they are defined");
        }

        for (var i = 0; i < current.Count; i++)
        {
            if (requested[i].Id is { } id && id != current[i].Id)
            {
                return ProductErrors.OptionsLocked("the order of the options cannot change once they are defined");
            }
        }

        // Matching first so that nothing is mutated when a value turns out to be in use or unknown.
        var plans = new List<(ProductOption Option, List<(ProductOptionValue? Existing, OptionValueInput Input)> Matches, List<ProductOptionValue> Removed)>();
        for (var i = 0; i < current.Count; i++)
        {
            var option = current[i];
            var request = requested[i];
            var matches = new (ProductOptionValue? Existing, OptionValueInput Input)[request.Values.Count];
            var taken = new HashSet<Guid>();
            for (var j = 0; j < request.Values.Count; j++)
            {
                if (request.Values[j].Id is not { } valueId)
                {
                    continue;
                }

                var found = option.Values.FirstOrDefault(existing => existing.Id == valueId);
                if (found is null)
                {
                    return Error.Validation($"options[{i}].values[{j}].id", "is not a value of the option", "unknown_value");
                }

                if (!taken.Add(valueId))
                {
                    return Error.Validation($"options[{i}].values[{j}].id", "is listed twice", "duplicate");
                }

                matches[j] = (found, request.Values[j]);
            }

            for (var j = 0; j < request.Values.Count; j++)
            {
                if (request.Values[j].Id is not null)
                {
                    continue;
                }

                var text = request.Values[j].Value.Trim();
                var byText = option.Values.FirstOrDefault(existing => !taken.Contains(existing.Id) && string.Equals(existing.Value, text, StringComparison.OrdinalIgnoreCase));
                if (byText is not null)
                {
                    taken.Add(byText.Id);
                }

                matches[j] = (byText, request.Values[j]);
            }

            var removed = option.Values.Where(existing => !taken.Contains(existing.Id)).ToList();
            if (removed.FirstOrDefault(value => usedValueIds.Contains(value.Id)) is { } inUse)
            {
                return ProductErrors.OptionValueInUse(option.Name, inUse.Value);
            }

            plans.Add((option, [.. matches], removed));
        }

        for (var i = 0; i < plans.Count; i++)
        {
            var (option, matches, removed) = plans[i];
            var name = requested[i].Name.Trim();
            if (option.Name != name)
            {
                option.Name = name;
                change.Renamed = true;
            }

            foreach (var value in removed)
            {
                option.RemoveValue(value);
                change.RemovedValues.Add(value);
            }

            for (var j = 0; j < matches.Count; j++)
            {
                var (existing, input) = matches[j];
                var text = input.Value.Trim();
                if (existing is null)
                {
                    change.AddedValues.Add(option.AddValue(text, j + 1));
                    continue;
                }

                if (existing.Value != text || existing.SortOrder != j + 1)
                {
                    existing.Value = text;
                    existing.SortOrder = j + 1;
                    change.Renamed = true;
                }
            }
        }

        return change;
    }

    private static Result Validate(IReadOnlyList<OptionInput> requested)
    {
        if (requested.Count > MaxOptions)
        {
            return Error.Validation("options", $"a product has at most {MaxOptions} options", "too_many");
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < requested.Count; i++)
        {
            var name = requested[i].Name?.Trim() ?? string.Empty;
            if (name.Length is 0 or > MaxText)
            {
                return Error.Validation($"options[{i}].name", $"must be 1 to {MaxText} characters", "invalid_name");
            }

            if (!names.Add(name))
            {
                return Error.Validation($"options[{i}].name", "is used by another option of the product", "duplicate");
            }

            var values = requested[i].Values ?? [];
            if (values.Count is 0 or > MaxValues)
            {
                return Error.Validation($"options[{i}].values", $"an option has 1 to {MaxValues} values", "invalid_count");
            }

            var texts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var j = 0; j < values.Count; j++)
            {
                var text = values[j].Value?.Trim() ?? string.Empty;
                if (text.Length is 0 or > MaxText)
                {
                    return Error.Validation($"options[{i}].values[{j}].value", $"must be 1 to {MaxText} characters", "invalid_value");
                }

                if (!texts.Add(text))
                {
                    return Error.Validation($"options[{i}].values[{j}].value", "is used by another value of the option", "duplicate");
                }
            }
        }

        return Result.Success();
    }
}
