// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Tests;

internal static class OptionFixtures
{
    public static readonly Guid ProductId = Guid.CreateVersion7();

    public static OptionInput Axis(string name, params string[] values) => new(null, name, [.. values.Select(value => new OptionValueInput(null, value))]);

    /// <summary>Talla [S, M] and Color [Rojo, Azul], as a first definition would create them.</summary>
    public static IReadOnlyList<ProductOption> TallaColor() =>
        OptionDefinition.Apply(ProductId, [], new HashSet<Guid>(), 1, [Axis("Talla", "S", "M"), Axis("Color", "Rojo", "Azul")]).Value.AddedOptions;

    public static OptionInput Same(ProductOption option, params string[] values) =>
        new(option.Id, option.Name, [.. values.Select(value => new OptionValueInput(option.Values.FirstOrDefault(existing => existing.Value == value)?.Id, value))]);

    public static IReadOnlyList<OptionSelection> Pick(IReadOnlyList<ProductOption> options, params string[] values) =>
        [.. options.Select((option, index) => new OptionSelection(option, option.Values.Single(value => value.Value == values[index])))];
}

public sealed class OptionDefinitionTests
{
    private static Error FailureOf(Result<OptionsChange> result)
    {
        Assert.True(result.IsFailure);
        return result.Error;
    }

    [Fact]
    public void A_first_definition_creates_ordered_axes_and_values()
    {
        var options = OptionFixtures.TallaColor();

        Assert.Equal(["Talla", "Color"], options.Select(option => option.Name));
        Assert.Equal([1, 2], options.Select(option => option.Position));
        Assert.Equal(["S", "M"], options[0].Values.OrderBy(value => value.SortOrder).Select(value => value.Value));
        Assert.Equal([1, 2], options[0].Values.Select(value => value.SortOrder));
    }

    [Fact]
    public void A_first_definition_is_reported_as_defined()
    {
        var change = OptionDefinition.Apply(OptionFixtures.ProductId, [], new HashSet<Guid>(), 1, [OptionFixtures.Axis("Talla", "S")]).Value;

        Assert.True(change.Defined);
        Assert.False(change.Cleared);
        Assert.True(change.HasChanges);
    }

    [Fact]
    public void An_empty_definition_on_a_product_without_options_changes_nothing() =>
        Assert.False(OptionDefinition.Apply(OptionFixtures.ProductId, [], new HashSet<Guid>(), 1, []).Value.HasChanges);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("0123456789012345678901234567890")]
    public void Axis_names_have_1_to_30_characters(string name) =>
        Assert.Equal(ErrorCodes.ValidationFailed, FailureOf(OptionDefinition.Apply(OptionFixtures.ProductId, [], new HashSet<Guid>(), 1, [OptionFixtures.Axis(name, "S")])).Code);

    [Fact]
    public void A_product_has_at_most_three_axes() =>
        Assert.Equal(ErrorCodes.ValidationFailed, FailureOf(OptionDefinition.Apply(OptionFixtures.ProductId, [], new HashSet<Guid>(), 1, [.. "ABCD".Select(letter => OptionFixtures.Axis(letter.ToString(), "x"))])).Code);

    [Fact]
    public void Axis_names_are_unique_ignoring_case() =>
        Assert.Equal(ErrorCodes.ValidationFailed, FailureOf(OptionDefinition.Apply(OptionFixtures.ProductId, [], new HashSet<Guid>(), 1, [OptionFixtures.Axis("Talla", "S"), OptionFixtures.Axis(" talla ", "M")])).Code);

    [Fact]
    public void Values_are_unique_ignoring_case_within_an_axis() =>
        Assert.Equal(ErrorCodes.ValidationFailed, FailureOf(OptionDefinition.Apply(OptionFixtures.ProductId, [], new HashSet<Guid>(), 1, [OptionFixtures.Axis("Talla", "S", "s")])).Code);

    [Fact]
    public void The_same_value_may_appear_in_different_axes() =>
        Assert.True(OptionDefinition.Apply(OptionFixtures.ProductId, [], new HashSet<Guid>(), 1, [OptionFixtures.Axis("Talla", "Único"), OptionFixtures.Axis("Color", "Único")]).IsSuccess);

    [Fact]
    public void An_axis_has_between_1_and_50_values()
    {
        Assert.Equal(ErrorCodes.ValidationFailed, FailureOf(OptionDefinition.Apply(OptionFixtures.ProductId, [], new HashSet<Guid>(), 1, [OptionFixtures.Axis("Talla")])).Code);
        Assert.True(OptionDefinition.Apply(OptionFixtures.ProductId, [], new HashSet<Guid>(), 1, [OptionFixtures.Axis("Talla", [.. Enumerable.Range(1, 50).Select(number => $"T{number}")])]).IsSuccess);
        Assert.Equal(ErrorCodes.ValidationFailed, FailureOf(OptionDefinition.Apply(OptionFixtures.ProductId, [], new HashSet<Guid>(), 1, [OptionFixtures.Axis("Talla", [.. Enumerable.Range(1, 51).Select(number => $"T{number}")])])).Code);
    }

    [Fact]
    public void A_value_has_1_to_30_characters()
    {
        Assert.Equal(ErrorCodes.ValidationFailed, FailureOf(OptionDefinition.Apply(OptionFixtures.ProductId, [], new HashSet<Guid>(), 1, [OptionFixtures.Axis("Talla", "")])).Code);
        Assert.Equal(ErrorCodes.ValidationFailed, FailureOf(OptionDefinition.Apply(OptionFixtures.ProductId, [], new HashSet<Guid>(), 1, [OptionFixtures.Axis("Talla", new string('x', 31))])).Code);
    }

    [Fact]
    public void Once_defined_axes_cannot_be_added()
    {
        var options = OptionFixtures.TallaColor();

        var error = FailureOf(OptionDefinition.Apply(OptionFixtures.ProductId, options, new HashSet<Guid>(), 1, [OptionFixtures.Same(options[0], "S", "M"), OptionFixtures.Same(options[1], "Rojo", "Azul"), OptionFixtures.Axis("Material", "Algodón")]));

        Assert.Equal(ErrorCodes.OptionsLocked, error.Code);
    }

    [Fact]
    public void Once_defined_axes_cannot_be_removed_while_there_are_several_variants()
    {
        var options = OptionFixtures.TallaColor();

        Assert.Equal(ErrorCodes.OptionsLocked, FailureOf(OptionDefinition.Apply(OptionFixtures.ProductId, options, new HashSet<Guid>(), 4, [OptionFixtures.Same(options[0], "S", "M")])).Code);
        Assert.Equal(ErrorCodes.OptionsLocked, FailureOf(OptionDefinition.Apply(OptionFixtures.ProductId, options, new HashSet<Guid>(), 4, [])).Code);
    }

    [Fact]
    public void Once_defined_axes_cannot_be_reordered()
    {
        var options = OptionFixtures.TallaColor();

        var error = FailureOf(OptionDefinition.Apply(OptionFixtures.ProductId, options, new HashSet<Guid>(), 1, [OptionFixtures.Same(options[1], "Rojo", "Azul"), OptionFixtures.Same(options[0], "S", "M")]));

        Assert.Equal(ErrorCodes.OptionsLocked, error.Code);
    }

    [Fact]
    public void All_options_may_be_removed_when_the_product_has_a_single_variant()
    {
        var options = OptionFixtures.TallaColor();

        var change = OptionDefinition.Apply(OptionFixtures.ProductId, options, new HashSet<Guid>(), 1, []).Value;

        Assert.True(change.Cleared);
        Assert.Equal(2, change.RemovedOptions.Count);
    }

    [Fact]
    public void Axes_and_values_can_be_renamed_by_id_and_reordered()
    {
        var options = OptionFixtures.TallaColor();
        var s = options[0].Values.Single(value => value.Value == "S");
        var m = options[0].Values.Single(value => value.Value == "M");

        var change = OptionDefinition.Apply(
            OptionFixtures.ProductId,
            options,
            new HashSet<Guid> { s.Id, m.Id },
            1,
            [
                new OptionInput(options[0].Id, "Tamaño", [new OptionValueInput(m.Id, "Mediana"), new OptionValueInput(s.Id, "Chica")]),
                OptionFixtures.Same(options[1], "Rojo", "Azul"),
            ]).Value;

        Assert.True(change.Renamed);
        Assert.Equal("Tamaño", options[0].Name);
        Assert.Equal(("Mediana", 1), (m.Value, m.SortOrder));
        Assert.Equal(("Chica", 2), (s.Value, s.SortOrder));
        Assert.Empty(change.AddedValues);
        Assert.Empty(change.RemovedValues);
    }

    [Fact]
    public void Values_can_be_added()
    {
        var options = OptionFixtures.TallaColor();

        var change = OptionDefinition.Apply(OptionFixtures.ProductId, options, new HashSet<Guid>(), 1, [OptionFixtures.Axis("Talla", "S", "M", "L") with { Id = options[0].Id }, OptionFixtures.Same(options[1], "Rojo", "Azul")]).Value;

        Assert.Equal(["L"], change.AddedValues.Select(value => value.Value));
        Assert.Equal(3, options[0].Values.Count);
    }

    [Fact]
    public void A_value_without_id_reuses_the_existing_value_with_the_same_text()
    {
        var options = OptionFixtures.TallaColor();
        var rojo = options[1].Values.Single(value => value.Value == "Rojo");

        var change = OptionDefinition.Apply(
            OptionFixtures.ProductId,
            options,
            new HashSet<Guid> { rojo.Id },
            1,
            [OptionFixtures.Axis("Talla", "S", "M"), OptionFixtures.Axis("Color", "ROJO", "Azul")]).Value;

        Assert.Empty(change.RemovedValues);
        Assert.Empty(change.AddedValues);
        Assert.Equal("ROJO", rojo.Value);
    }

    [Fact]
    public void A_value_used_by_a_variant_cannot_be_removed()
    {
        var options = OptionFixtures.TallaColor();
        var rojo = options[1].Values.Single(value => value.Value == "Rojo");

        var error = FailureOf(OptionDefinition.Apply(OptionFixtures.ProductId, options, new HashSet<Guid> { rojo.Id }, 2, [OptionFixtures.Same(options[0], "S", "M"), OptionFixtures.Same(options[1], "Azul")]));

        Assert.Equal(ErrorCodes.OptionValueInUse, error.Code);
        Assert.Equal(2, options[1].Values.Count);
    }

    [Fact]
    public void An_unused_value_can_be_removed()
    {
        var options = OptionFixtures.TallaColor();

        var change = OptionDefinition.Apply(OptionFixtures.ProductId, options, new HashSet<Guid>(), 1, [OptionFixtures.Same(options[0], "S", "M"), OptionFixtures.Same(options[1], "Azul")]).Value;

        Assert.Equal(["Rojo"], change.RemovedValues.Select(value => value.Value));
        Assert.Equal(["Azul"], options[1].Values.Select(value => value.Value));
    }

    [Fact]
    public void An_unknown_value_id_is_a_validation_error()
    {
        var options = OptionFixtures.TallaColor();

        var error = FailureOf(OptionDefinition.Apply(
            OptionFixtures.ProductId,
            options,
            new HashSet<Guid>(),
            1,
            [new OptionInput(options[0].Id, "Talla", [new OptionValueInput(Guid.NewGuid(), "S")]), OptionFixtures.Same(options[1], "Rojo", "Azul")]));

        Assert.Equal(ErrorCodes.ValidationFailed, error.Code);
    }
}

public sealed class VariantCombinationTests
{
    [Fact]
    public void Resolve_matches_axes_and_values_ignoring_case_and_returns_them_in_axis_order()
    {
        var options = OptionFixtures.TallaColor();

        var selections = VariantCombinations.Resolve(options, new Dictionary<string, string> { ["color"] = "AZUL", ["TALLA"] = "m" }).Value;

        Assert.Equal(["M", "Azul"], selections.Select(selection => selection.Value.Value));
    }

    [Fact]
    public void Resolve_requires_one_value_for_every_axis()
    {
        var options = OptionFixtures.TallaColor();

        var result = VariantCombinations.Resolve(options, new Dictionary<string, string> { ["Talla"] = "M" });

        Assert.True(result.IsFailure);
        Assert.Equal("option_values.Color", result.Error.Errors![0].Field);
    }

    [Fact]
    public void Resolve_rejects_unknown_axes_and_values()
    {
        var options = OptionFixtures.TallaColor();

        Assert.True(VariantCombinations.Resolve(options, new Dictionary<string, string> { ["Talla"] = "M", ["Color"] = "Rojo", ["Material"] = "Lana" }).IsFailure);
        Assert.True(VariantCombinations.Resolve(options, new Dictionary<string, string> { ["Talla"] = "XXL", ["Color"] = "Rojo" }).IsFailure);
        Assert.True(VariantCombinations.Resolve(options, null).IsFailure);
    }

    [Fact]
    public void Resolve_rejects_an_axis_listed_twice_with_different_casing()
    {
        var options = OptionFixtures.TallaColor();

        Assert.True(VariantCombinations.Resolve(options, new Dictionary<string, string> { ["Talla"] = "M", ["talla"] = "S", ["Color"] = "Rojo" }).IsFailure);
    }

    [Fact]
    public void The_key_identifies_the_combination_whatever_the_order()
    {
        var options = OptionFixtures.TallaColor();
        var pick = OptionFixtures.Pick(options, "M", "Rojo");

        Assert.Equal(VariantCombinations.Key(pick.Select(item => item.Value.Id)), VariantCombinations.Key(pick.Reverse().Select(item => item.Value.Id)));
        Assert.NotEqual(VariantCombinations.Key(pick.Select(item => item.Value.Id)), VariantCombinations.Key(OptionFixtures.Pick(options, "M", "Azul").Select(item => item.Value.Id)));
    }

    [Fact]
    public void The_suffix_joins_the_values_in_axis_order() =>
        Assert.Equal("M / Rojo", VariantCombinations.Suffix(OptionFixtures.Pick(OptionFixtures.TallaColor(), "M", "Rojo").Reverse()));

    [Fact]
    public void Missing_lists_every_combination_that_has_no_variant_in_option_and_value_order()
    {
        var options = OptionFixtures.TallaColor();
        var existing = new HashSet<string> { VariantCombinations.Key(OptionFixtures.Pick(options, "S", "Azul").Select(item => item.Value.Id)) };

        var missing = VariantCombinations.Missing(options, existing);

        Assert.Equal(["S / Rojo", "M / Rojo", "M / Azul"], missing.Select(VariantCombinations.Suffix));
    }

    [Fact]
    public void Missing_is_empty_when_every_combination_exists()
    {
        var options = OptionFixtures.TallaColor();
        var all = VariantCombinations.Missing(options, new HashSet<string>());
        Assert.Equal(4, all.Count);

        Assert.Empty(VariantCombinations.Missing(options, all.Select(selection => VariantCombinations.Key(selection.Select(item => item.Value.Id))).ToHashSet()));
    }

    [Fact]
    public void A_product_holds_at_most_100_variants()
    {
        Assert.True(VariantCombinations.EnsureCapacity(99, 1).IsSuccess);
        Assert.True(VariantCombinations.EnsureCapacity(0, 100).IsSuccess);
        var error = VariantCombinations.EnsureCapacity(100, 1).Error;
        Assert.Equal(ErrorCodes.VariantLimitExceeded, error.Code);
        Assert.Equal(ErrorCodes.VariantLimitExceeded, VariantCombinations.EnsureCapacity(60, 41).Error.Code);
    }
}

public sealed class VariantLifecycleTests
{
    private static ProductVariant Variant(IReadOnlyList<ProductOption>? options = null, params string[] values) =>
        ProductVariant.CreateWithOptions(OptionFixtures.ProductId, "TS-1", 30000m, 10000m, false, null, OptionFixtures.Pick(options ?? OptionFixtures.TallaColor(), values.Length == 0 ? ["S", "Rojo"] : values)).Value;

    [Fact]
    public void An_additional_variant_derives_its_suffix_and_keeps_one_value_per_axis_and_is_not_the_default()
    {
        var variant = Variant(values: ["M", "Azul"]);

        Assert.Equal("M / Azul", variant.NameSuffix);
        Assert.Equal(2, variant.OptionValues.Count);
        Assert.False(variant.IsDefault);
    }

    [Fact]
    public void An_additional_variant_validates_money() =>
        Assert.True(ProductVariant.CreateWithOptions(OptionFixtures.ProductId, "TS-1", -1m, 0m, false, null, OptionFixtures.Pick(OptionFixtures.TallaColor(), "S", "Rojo")).IsFailure);

    [Fact]
    public void Re_combining_changes_the_values_and_the_suffix()
    {
        var options = OptionFixtures.TallaColor();
        var variant = Variant(options, "S", "Rojo");

        var changed = variant.AssignOptionValues(OptionFixtures.Pick(options, "M", "Rojo"));

        Assert.True(changed);
        Assert.Equal("M / Rojo", variant.NameSuffix);
        Assert.False(variant.AssignOptionValues(OptionFixtures.Pick(options, "M", "Rojo")));
    }

    [Fact]
    public void Clearing_the_option_values_clears_the_suffix()
    {
        var variant = Variant();

        var removed = variant.ClearOptionValues();

        Assert.Equal(2, removed.Count);
        Assert.Empty(variant.OptionValues);
        Assert.Null(variant.NameSuffix);
    }

    [Fact]
    public void The_default_variant_cannot_be_archived()
    {
        var variant = ProductVariant.CreateDefault(OptionFixtures.ProductId, "TS-0", 1000m, 0m, false, null).Value;

        Assert.Equal(ErrorCodes.VariantIsDefault, variant.CanArchive(3).Error.Code);
    }

    [Fact]
    public void The_last_active_variant_cannot_be_archived()
    {
        var variant = Variant();

        Assert.Equal(ErrorCodes.LastActiveVariant, variant.CanArchive(0).Error.Code);
        Assert.True(variant.CanArchive(1).IsSuccess);
    }

    [Fact]
    public void An_archived_variant_cannot_become_the_default()
    {
        var variant = Variant();
        variant.Archive();

        var result = variant.MakeDefault();

        Assert.Equal(ErrorCodes.VariantInactive, result.Error.Code);
        Assert.False(variant.IsDefault);
    }

    [Fact]
    public void An_active_variant_becomes_the_default_and_the_old_one_loses_the_flag()
    {
        var previous = ProductVariant.CreateDefault(OptionFixtures.ProductId, "TS-0", 1000m, 0m, false, null).Value;
        var variant = Variant();

        Assert.True(variant.MakeDefault().IsSuccess);
        previous.LoseDefault();

        Assert.True(variant.IsDefault);
        Assert.False(previous.IsDefault);
    }

    [Fact]
    public void Deleting_a_variant_releases_its_option_values()
    {
        var variant = Variant();

        variant.SoftDelete(DateTimeOffset.UtcNow);

        Assert.Empty(variant.OptionValues);
    }
}
