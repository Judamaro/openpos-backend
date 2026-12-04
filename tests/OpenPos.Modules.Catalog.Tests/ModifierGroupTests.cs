// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Tests;

/// <summary>CAT-05: the rules of a modifier group and its options.</summary>
public sealed class ModifierGroupTests
{
    private static ModifierOptionInput Option(string name, decimal delta = 0m, Guid? id = null, Guid? consumes = null, decimal? quantity = null) =>
        new(id, name, delta, consumes, quantity, null);

    private static ModifierGroup Group(int min = 0, int max = 3, params string[] names) =>
        ModifierGroup.Create(null, "Extras", min, max, [.. (names.Length == 0 ? ["Queso", "Tocineta"] : names).Select(name => Option(name, 1000m))]).Value;

    [Fact]
    public void A_group_is_created_active_with_ordered_options()
    {
        var group = Group();

        Assert.Equal(ItemStatus.Active, group.Status);
        Assert.Equal(["Queso", "Tocineta"], group.Options.OrderBy(option => option.SortOrder).Select(option => option.Name));
        Assert.Equal([1, 2], group.Options.OrderBy(option => option.SortOrder).Select(option => option.SortOrder));
        Assert.All(group.Options, option => Assert.Equal(group.Id, option.GroupId));
    }

    [Theory]
    [InlineData("", 0, 1)]
    [InlineData("Extras", -1, 1)]
    [InlineData("Extras", 0, 0)]
    [InlineData("Extras", 3, 2)]
    public void Invalid_limits_or_names_are_rejected(string name, int min, int max)
    {
        var result = ModifierGroup.Create(null, name, min, max, [Option("A"), Option("B"), Option("C")]);

        Assert.True(result.IsFailure);
    }

    [Fact]
    public void The_minimum_cannot_exceed_the_active_options()
    {
        Assert.True(ModifierGroup.Create(null, "Término", 2, 2, [Option("Medio")]).IsFailure);
        Assert.True(ModifierGroup.Create(null, "Término", 1, 1, [Option("Medio")]).IsSuccess);
    }

    [Fact]
    public void A_group_needs_between_one_and_thirty_options_and_non_negative_deltas()
    {
        Assert.True(ModifierGroup.Create(null, "G", 0, 1, []).IsFailure);
        Assert.True(ModifierGroup.Create(null, "G", 0, 1, [.. Enumerable.Range(1, 31).Select(index => Option("O" + index))]).IsFailure);
        Assert.True(ModifierGroup.Create(null, "G", 0, 1, [Option("A", -1m)]).IsFailure);
        Assert.True(ModifierGroup.Create(null, "G", 0, 1, [Option("")]).IsFailure);
    }

    [Fact]
    public void Consumption_needs_both_the_variant_and_a_positive_quantity()
    {
        var variant = Guid.NewGuid();

        Assert.True(ModifierGroup.Create(null, "G", 0, 1, [Option("A", 0m, consumes: variant)]).IsFailure);
        Assert.True(ModifierGroup.Create(null, "G", 0, 1, [Option("A", 0m, null, null, 1m)]).IsFailure);
        Assert.True(ModifierGroup.Create(null, "G", 0, 1, [Option("A", 0m, consumes: variant, quantity: 0m)]).IsFailure);
        Assert.True(ModifierGroup.Create(null, "G", 0, 1, [Option("A", 0m, consumes: variant, quantity: 1.5m)]).IsSuccess);
    }

    [Fact]
    public void Replacing_options_updates_by_id_creates_without_id_and_archives_the_missing()
    {
        var group = Group(0, 3, "Queso", "Tocineta", "Huevo");
        var queso = group.Options.Single(option => option.Name == "Queso");
        var tocineta = group.Options.Single(option => option.Name == "Tocineta");

        var change = group.ReplaceOptions([Option("Tocineta crocante", 4000m, tocineta.Id), Option("Aguacate", 2500m)]);

        Assert.True(change.IsSuccess);
        Assert.True(change.Value.HasChanges);
        Assert.Single(change.Value.Added);
        Assert.Equal("Tocineta crocante", tocineta.Name);
        Assert.Equal(4000m, tocineta.PriceDelta);
        Assert.Equal(ItemStatus.Archived, queso.Status);
        Assert.Equal(ItemStatus.Archived, group.Options.Single(option => option.Name == "Huevo").Status);
        Assert.Equal(ItemStatus.Active, change.Value.Added[0].Status);
    }

    [Fact]
    public void Replacing_with_an_option_of_another_group_fails_and_the_same_list_changes_nothing()
    {
        var group = Group();
        var same = group.Options.Select(option => Option(option.Name, option.PriceDelta, option.Id)).ToList();

        Assert.True(group.ReplaceOptions([Option("X", 0m, Guid.NewGuid())]).IsFailure);
        Assert.False(group.ReplaceOptions(same).Value.HasChanges);
    }

    [Fact]
    public void Archiving_and_restoring_are_idempotent()
    {
        var group = Group();

        Assert.True(group.Archive());
        Assert.False(group.Archive());
        Assert.Equal(ItemStatus.Archived, group.Status);
        Assert.True(group.Restore());
        Assert.False(group.Restore());
    }

    [Fact]
    public void Update_reports_the_fields_that_changed_and_keeps_the_group_satisfiable()
    {
        var group = Group(0, 3);

        var changed = group.Update("Adicionales", 1, null);

        Assert.True(changed.IsSuccess);
        Assert.Contains("name", changed.Value);
        Assert.Contains("min_select", changed.Value);
        Assert.Empty(group.Update("Adicionales", 1, 3).Value);
        Assert.True(group.Update(null, 5, null).IsFailure);
    }
}
