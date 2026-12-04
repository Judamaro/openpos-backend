// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Tests;

/// <summary>CAT-05: modifier sub-lines in the sale (quantity, discounts, split, merge) and the validation of the chosen options.</summary>
public sealed class ModifierSaleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private static Sale NewSale() =>
        Sale.Create(new NewSale(null, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "XXX", 0, RoundingMode.HalfUp, false), Now).Value;

    private static LineSpec Burger(bool noDiscount = false) =>
        new(Guid.NewGuid(), "HAM", "Hamburguesa", 18000m, false, SellBy.Unit, null, noDiscount, TaxProfileSnapshot.None);

    private static readonly ModifierSpec Cheese = new(Guid.NewGuid(), "Extra queso", 2000m);
    private static readonly ModifierSpec NoOnion = new(Guid.NewGuid(), "Sin cebolla", 0m);

    private static (Sale Sale, SaleLine Parent) WithModifiers(decimal quantity = 2m, bool noDiscount = false)
    {
        var sale = NewSale();
        var parent = sale.AddLine(Burger(noDiscount), quantity, [Cheese, NoOnion], Now).Value;
        return (sale, parent);
    }

    private static IEnumerable<SaleLine> Subs(Sale sale) => sale.Lines.Where(line => line.IsModifier);

    [Fact]
    public void Sub_lines_follow_the_parent_quantity_price_delta_and_variant()
    {
        var (sale, parent) = WithModifiers();

        Assert.Equal(3, sale.Lines.Count);
        Assert.All(Subs(sale), sub =>
        {
            Assert.Equal(parent.Id, sub.ParentLineId);
            Assert.Equal(parent.VariantId, sub.VariantId);
            Assert.Equal(2m, sub.Quantity);
        });
        Assert.Equal(4000m, Subs(sale).Single(sub => sub.ModifierOptionId == Cheese.OptionId).Total);
        Assert.Equal(0m, Subs(sale).Single(sub => sub.ModifierOptionId == NoOnion.OptionId).Total);
        Assert.Equal(36000m + 4000m, sale.Total);
        Assert.Equal([1, 2, 3], sale.Lines.OrderBy(line => line.LineNo).Select(line => line.LineNo));
    }

    [Fact]
    public void Changing_the_parent_quantity_propagates_and_removing_it_removes_the_sub_lines()
    {
        var (sale, parent) = WithModifiers();

        Assert.True(sale.ChangeQuantity(parent.Id, 3m, Now).IsSuccess);
        Assert.All(Subs(sale), sub => Assert.Equal(3m, sub.Quantity));
        Assert.Equal(54000m + 6000m, sale.Total);

        Assert.True(sale.RemoveLine(parent.Id, Now).IsSuccess);
        Assert.Empty(sale.Lines);
        Assert.Equal(0m, sale.Total);
    }

    [Fact]
    public void A_sub_line_cannot_be_edited_removed_or_discounted_directly()
    {
        var (sale, _) = WithModifiers();
        var sub = Subs(sale).First();

        Assert.Equal(ErrorCodes.LineIsModifier, sale.ChangeQuantity(sub.Id, 5m, Now).Error.Code);
        Assert.Equal(ErrorCodes.LineIsModifier, sale.RemoveLine(sub.Id, Now).Error.Code);
        Assert.Equal(ErrorCodes.LineIsModifier, sale.SetLineDiscount(sub.Id, new DiscountInput(DiscountKind.Percent, 10m), "PROMOTION", Now).Error.Code);
    }

    [Fact]
    public void A_line_with_modifiers_does_not_merge_with_a_plain_one_of_the_same_variant()
    {
        var sale = NewSale();
        var spec = Burger();
        sale.AddLine(spec, 1m, [Cheese], Now);

        sale.AddLine(spec, 1m, Now);

        Assert.Equal(2, sale.Lines.Count(line => !line.IsModifier));
    }

    [Fact]
    public void The_line_discount_does_not_reach_the_sub_lines()
    {
        var (sale, parent) = WithModifiers(1m);

        Assert.True(sale.SetLineDiscount(parent.Id, new DiscountInput(DiscountKind.Percent, 10m), "PROMOTION", Now).IsSuccess);

        Assert.Equal(1800m, parent.DiscountAmount);
        Assert.All(Subs(sale), sub => Assert.Equal(0m, sub.DiscountAmount));
        Assert.Equal(16200m + 2000m, sale.Total);
    }

    [Fact]
    public void The_document_discount_prorates_over_the_sub_lines()
    {
        var (sale, parent) = WithModifiers(1m);

        Assert.True(sale.SetDocumentDiscount(new DiscountInput(DiscountKind.Percent, 10m), "PROMOTION", Now).IsSuccess);

        var shares = sale.Lines.Sum(line => line.DocumentDiscountShare);
        Assert.Equal(2000m, shares);
        Assert.Equal(1800m, parent.DocumentDiscountShare);
        Assert.Equal(200m, Subs(sale).Single(sub => sub.ModifierOptionId == Cheese.OptionId).DocumentDiscountShare);
        Assert.Equal(0m, Subs(sale).Single(sub => sub.ModifierOptionId == NoOnion.OptionId).DocumentDiscountShare);
        Assert.Equal(18000m, sale.Total);
    }

    [Fact]
    public void A_no_discount_parent_makes_its_modifiers_not_discountable_too()
    {
        var (sale, _) = WithModifiers(1m, noDiscount: true);

        var result = sale.SetDocumentDiscount(new DiscountInput(DiscountKind.Percent, 10m), "PROMOTION", Now);

        Assert.True(result.IsFailure);
    }

    [Fact]
    public void Split_moves_the_sub_lines_with_their_parent_and_refuses_them_as_parts()
    {
        var (sale, parent) = WithModifiers(2m);
        var sub = Subs(sale).First();

        var rejected = sale.Split([new SplitPart([new SplitLineQuantity(sub.Id, 1m)]), new SplitPart([new SplitLineQuantity(parent.Id, 1m)])], Guid.NewGuid(), Now);
        Assert.True(rejected.IsFailure);

        var children = sale.Split([new SplitPart([new SplitLineQuantity(parent.Id, 1m)]), new SplitPart([new SplitLineQuantity(parent.Id, 1m)])], Guid.NewGuid(), Now).Value;

        Assert.All(children, child =>
        {
            Assert.Equal(3, child.Lines.Count);
            var childParent = child.Lines.Single(line => !line.IsModifier);
            Assert.All(child.Lines.Where(line => line.IsModifier), line =>
            {
                Assert.Equal(childParent.Id, line.ParentLineId);
                Assert.Equal(1m, line.Quantity);
            });
            Assert.Equal(20000m, child.Total);
        });
    }

    // ----- ModifierSelection -------------------------------------------------------------------------------------------------

    private static readonly ModifierOptionRule Medio = new(Guid.NewGuid(), "Medio", 0m);
    private static readonly ModifierOptionRule Tres = new(Guid.NewGuid(), "Tres cuartos", 0m);
    private static readonly ModifierOptionRule Queso = new(Guid.NewGuid(), "Queso", 2000m);
    private static readonly ModifierOptionRule Tocino = new(Guid.NewGuid(), "Tocino", 3000m);
    private static readonly ModifierGroupRule Term = new(Guid.NewGuid(), "Término", 1, 1, [Medio, Tres]);
    private static readonly ModifierGroupRule Extras = new(Guid.NewGuid(), "Extras", 0, 2, [Queso, Tocino]);

    [Fact]
    public void A_valid_selection_comes_out_in_presentation_order()
    {
        var result = ModifierSelection.Resolve([Term, Extras], [Tocino.OptionId, Queso.OptionId, Medio.OptionId]);

        Assert.True(result.IsSuccess);
        Assert.Equal([Medio.OptionId, Queso.OptionId, Tocino.OptionId], result.Value.Select(spec => spec.OptionId));
        Assert.Equal(2000m, result.Value[1].PriceDelta);
    }

    [Fact]
    public void An_empty_selection_is_valid_when_no_group_requires_one()
    {
        Assert.True(ModifierSelection.Resolve([Extras], null).IsSuccess);
        Assert.True(ModifierSelection.Resolve([], []).IsSuccess);
    }

    [Fact]
    public void Every_failing_group_gets_its_own_field_error()
    {
        var result = ModifierSelection.Resolve([Term, new ModifierGroupRule(Extras.GroupId, "Extras", 3, 3, [Queso, Tocino, new ModifierOptionRule(Guid.NewGuid(), "Huevo", 0m)])], []);

        Assert.True(result.IsFailure);
        Assert.Equal(ErrorCodes.ModifiersInvalid, result.Error.Code);
        Assert.Equal(2, result.Error.Errors!.Count);
        Assert.Contains(result.Error.Errors, error => error.Code == "min_select");
    }

    [Fact]
    public void Above_the_maximum_foreign_unknown_and_repeated_options_are_rejected()
    {
        Assert.True(ModifierSelection.Resolve([Term], [Medio.OptionId, Tres.OptionId]).IsFailure);
        Assert.True(ModifierSelection.Resolve([Term], [Medio.OptionId, Queso.OptionId]).IsFailure);
        Assert.True(ModifierSelection.Resolve([Term], [Medio.OptionId, Guid.NewGuid()]).IsFailure);
        Assert.True(ModifierSelection.Resolve([Extras], [Queso.OptionId, Queso.OptionId]).IsFailure);
        Assert.True(ModifierSelection.Resolve([], [Queso.OptionId]).IsFailure);
    }
}
