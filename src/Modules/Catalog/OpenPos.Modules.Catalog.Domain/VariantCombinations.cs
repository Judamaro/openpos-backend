// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>The value chosen for one option axis.</summary>
/// <param name="Option">The axis.</param>
/// <param name="Value">The chosen value.</param>
public sealed record OptionSelection(ProductOption Option, ProductOptionValue Value);

/// <summary>Combinations of option values: resolving what a client sent, uniqueness keys, name suffixes and the generation of missing ones (CAT-02 RN-3, RN-5).</summary>
public static class VariantCombinations
{
    /// <summary>The most variants a product may have (not counting deleted ones).</summary>
    public const int MaxVariants = 100;

    /// <summary>Resolves the values a client named (axis name to value text, case-insensitive) into one selection per axis.</summary>
    /// <param name="options">The options of the product, in position order.</param>
    /// <param name="requested">The axis names and value texts.</param>
    /// <returns>One selection per option in position order, or the validation error.</returns>
    public static Result<IReadOnlyList<OptionSelection>> Resolve(IReadOnlyList<ProductOption> options, IReadOnlyDictionary<string, string>? requested)
    {
        requested ??= new Dictionary<string, string>();
        var byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (axis, text) in requested)
        {
            if (!byName.TryAdd(axis.Trim(), text?.Trim() ?? string.Empty))
            {
                return Error.Validation($"option_values.{axis}", "is listed twice", "duplicate");
            }
        }

        var unknown = byName.Keys.FirstOrDefault(axis => options.All(option => !string.Equals(option.Name, axis, StringComparison.OrdinalIgnoreCase)));
        if (unknown is not null)
        {
            return Error.Validation($"option_values.{unknown}", "is not an option of the product", "unknown_option");
        }

        var selections = new List<OptionSelection>();
        foreach (var option in options)
        {
            if (!byName.TryGetValue(option.Name, out var text) || text.Length == 0)
            {
                return Error.Validation($"option_values.{option.Name}", "a value is required for every option", "required");
            }

            var value = option.Values.FirstOrDefault(candidate => string.Equals(candidate.Value, text, StringComparison.OrdinalIgnoreCase));
            if (value is null)
            {
                return Error.Validation($"option_values.{option.Name}", "is not one of the values of the option", "unknown_value");
            }

            selections.Add(new OptionSelection(option, value));
        }

        return selections;
    }

    /// <summary>The uniqueness key of a combination.</summary>
    /// <param name="valueIds">The value ids, one per axis.</param>
    /// <returns>The key.</returns>
    public static string Key(IEnumerable<Guid> valueIds) => string.Join('|', valueIds.Select(id => id.ToString("N")).Order(StringComparer.Ordinal));

    /// <summary>The name suffix derived from a selection, for example <c>M / Rojo</c>.</summary>
    /// <param name="selections">The selection.</param>
    /// <returns>The suffix.</returns>
    public static string Suffix(IEnumerable<OptionSelection> selections) =>
        string.Join(" / ", selections.OrderBy(selection => selection.Option.Position).Select(selection => selection.Value.Value));

    /// <summary>Checks that a product can take more variants.</summary>
    /// <param name="liveVariants">The variants that are not deleted.</param>
    /// <param name="adding">The variants about to be added.</param>
    /// <returns>Success, or VARIANT_LIMIT_EXCEEDED.</returns>
    public static Result EnsureCapacity(int liveVariants, int adding) =>
        liveVariants + adding > MaxVariants ? ProductErrors.VariantLimitExceeded(liveVariants, adding) : Result.Success();

    /// <summary>The combinations that no existing variant has, in option and value order.</summary>
    /// <param name="options">The options of the product, in position order.</param>
    /// <param name="existingKeys">The keys of the combinations that exist.</param>
    /// <returns>The missing combinations.</returns>
    public static IReadOnlyList<IReadOnlyList<OptionSelection>> Missing(IReadOnlyList<ProductOption> options, IReadOnlySet<string> existingKeys)
    {
        IEnumerable<IReadOnlyList<OptionSelection>> product = [[]];
        foreach (var option in options.OrderBy(item => item.Position))
        {
            var values = option.Values.OrderBy(value => value.SortOrder).ToList();
            product = product.SelectMany(prefix => values.Select(value => (IReadOnlyList<OptionSelection>)[.. prefix, new OptionSelection(option, value)]));
        }

        return [.. product.Where(selection => !existingKeys.Contains(Key(selection.Select(item => item.Value.Id))))];
    }
}
