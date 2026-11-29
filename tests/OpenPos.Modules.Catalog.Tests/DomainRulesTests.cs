// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Tests;

public sealed class SkuAndPrefixTests
{
    [Theory]
    [InlineData("Bebidas", "BEB")]
    [InlineData("Café y té", "CAF")]
    [InlineData("Ñandú", "NAN")]
    [InlineData("123", "CAT")]
    [InlineData("", "CAT")]
    public void Prefix_comes_from_the_first_letters_of_the_name(string name, string expected) => Assert.Equal(expected, CodePrefix.FromName(name));

    [Fact]
    public void Explicit_prefixes_are_normalized() => Assert.Equal("BEB1", CodePrefix.Normalize(" be-b1 "));

    [Theory]
    [InlineData("BEB", 42, "BEB-0042")]
    [InlineData("BEB", 12345, "BEB-12345")]
    [InlineData("", 1, "GEN-0001")]
    public void Generated_skus_use_four_digit_sequences(string prefix, long n, string expected) => Assert.Equal(expected, SkuFormat.Format(prefix, n));
}

public sealed class TaxPeriodTests
{
    private static DateOnly D(string text) => DateOnly.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void Consecutive_periods_do_not_overlap()
    {
        var until = new TaxPeriod(null, D("2026-12-31"));
        var from = new TaxPeriod(D("2027-01-01"), null);

        Assert.False(until.Overlaps(from));
        Assert.False(from.Overlaps(until));
    }

    [Fact]
    public void Sharing_a_day_overlaps() => Assert.True(new TaxPeriod(null, D("2027-01-01")).Overlaps(new TaxPeriod(D("2027-01-01"), null)));

    [Fact]
    public void Two_open_periods_overlap() => Assert.True(new TaxPeriod(null, null).Overlaps(new TaxPeriod(D("2030-01-01"), null)));

    [Fact]
    public void Contains_is_inclusive_on_both_ends()
    {
        var period = new TaxPeriod(D("2026-01-01"), D("2026-12-31"));
        Assert.True(period.Contains(D("2026-01-01")));
        Assert.True(period.Contains(D("2026-12-31")));
        Assert.False(period.Contains(D("2027-01-01")));
    }

    [Fact]
    public void An_inverted_period_is_rejected() => Assert.True(TaxPeriod.Create(D("2027-01-01"), D("2026-01-01")).IsFailure);

    [Fact]
    public void Overlap_is_checked_within_the_lineage_only()
    {
        var iva19 = TaxRate.Create("IVA", TaxRateType.Percent, 19, false, "01", null, D("2026-12-31")).Value;
        var iva20 = TaxRate.Create("iva", TaxRateType.Percent, 20, false, "01", D("2027-01-01"), null).Value;
        var iva20Early = TaxRate.Create("IVA", TaxRateType.Percent, 20, false, "01", D("2026-06-01"), null).Value;
        var inc = TaxRate.Create("INC", TaxRateType.Percent, 8, false, "04", null, null).Value;

        Assert.True(TaxRate.EnsureNoOverlap(iva20, [iva19, inc]).IsSuccess);
        Assert.Equal(ErrorCodes.RatePeriodOverlap, TaxRate.EnsureNoOverlap(iva20Early, [iva19]).Error.Code);
        Assert.True(TaxRate.EnsureNoOverlap(inc, [iva19]).IsSuccess);
    }

    [Fact]
    public void Inactive_rates_do_not_block_and_are_not_valid()
    {
        var old = TaxRate.Create("IVA", TaxRateType.Percent, 19, false, "01", null, null).Value;
        old.Update(new TaxRatePatch(Status: TaxStatus.Inactive));
        var next = TaxRate.Create("IVA", TaxRateType.Percent, 20, false, "01", null, null).Value;

        Assert.True(TaxRate.EnsureNoOverlap(next, [old]).IsSuccess);
        Assert.False(old.IsValidOn(D("2026-01-01")));
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(101, false)]
    [InlineData(19.1234567, false)]
    [InlineData(0, true)]
    [InlineData(19.5, true)]
    public void Percent_rates_are_validated(double rate, bool ok) =>
        Assert.Equal(ok, TaxRate.Create("X", TaxRateType.Percent, (decimal)rate, false, null, null, null).IsSuccess);
}

public sealed class TaxResolutionTests
{
    private static readonly Guid Root = Guid.NewGuid();
    private static readonly Guid Child = Guid.NewGuid();
    private static readonly Guid Leaf = Guid.NewGuid();

    private static Dictionary<Guid, TaxCategoryNode> Tree(Guid? rootProfile, Guid? childProfile, Guid? leafProfile) => new()
    {
        [Root] = new(Root, null, rootProfile),
        [Child] = new(Child, Root, childProfile),
        [Leaf] = new(Leaf, Child, leafProfile),
    };

    [Fact]
    public void Product_profile_wins()
    {
        var product = Guid.NewGuid();
        Assert.Equal((product, TaxSource.Product), TaxProfileResolution.Resolve(product, Leaf, Tree(Guid.NewGuid(), null, Guid.NewGuid()), Guid.NewGuid()));
    }

    [Fact]
    public void Own_category_comes_before_ancestors()
    {
        var own = Guid.NewGuid();
        Assert.Equal((own, TaxSource.Category), TaxProfileResolution.Resolve(null, Leaf, Tree(Guid.NewGuid(), Guid.NewGuid(), own), null));
    }

    [Fact]
    public void The_nearest_ancestor_is_reported_as_parent_category()
    {
        var parent = Guid.NewGuid();
        Assert.Equal((parent, TaxSource.ParentCategory), TaxProfileResolution.Resolve(null, Leaf, Tree(Guid.NewGuid(), parent, null), null));
    }

    [Fact]
    public void The_default_is_the_last_resort()
    {
        var fallback = Guid.NewGuid();
        Assert.Equal((fallback, TaxSource.Default), TaxProfileResolution.Resolve(null, Leaf, Tree(null, null, null), fallback));
        Assert.Equal((fallback, TaxSource.Default), TaxProfileResolution.Resolve(null, null, Tree(null, null, null), fallback));
        Assert.Null(TaxProfileResolution.Resolve(null, null, Tree(null, null, null), null));
    }

    [Fact]
    public void The_business_calendar_uses_the_local_date()
    {
        // 2027-01-01 00:05 in Bogota (UTC-5) is 05:05 UTC; 2026-12-31 23:55 local is still the old year.
        Assert.Equal(new DateOnly(2027, 1, 1), BusinessCalendar.LocalDate(new DateTimeOffset(2027, 1, 1, 5, 5, 0, TimeSpan.Zero), "America/Bogota"));
        Assert.Equal(new DateOnly(2026, 12, 31), BusinessCalendar.LocalDate(new DateTimeOffset(2027, 1, 1, 4, 55, 0, TimeSpan.Zero), "America/Bogota"));
    }
}

public sealed class CategoryTreeTests
{
    private static (CategoryTree Tree, Guid[] Ids) Chain(int levels)
    {
        var refs = new List<CategoryRef>();
        Guid? parent = null;
        var ids = new List<Guid>();
        for (var i = 0; i < levels; i++)
        {
            var id = Guid.NewGuid();
            refs.Add(new CategoryRef(id, parent, $"N{i + 1}"));
            ids.Add(id);
            parent = id;
        }

        return (new CategoryTree(refs), [.. ids]);
    }

    [Fact]
    public void Four_levels_are_allowed_and_the_fifth_is_not()
    {
        var (three, threeIds) = Chain(3);
        Assert.True(three.CheckAttach(null, threeIds[2]).IsSuccess);

        var (four, fourIds) = Chain(4);
        Assert.Equal(ErrorCodes.CategoryDepthExceeded, four.CheckAttach(null, fourIds[3]).Error.Code);
    }

    [Fact]
    public void Moving_a_subtree_counts_its_height()
    {
        var root = new CategoryRef(Guid.NewGuid(), null, "A");
        var b = new CategoryRef(Guid.NewGuid(), root.Id, "B");
        var c = new CategoryRef(Guid.NewGuid(), b.Id, "C");
        var other = new CategoryRef(Guid.NewGuid(), null, "X");
        var other2 = new CategoryRef(Guid.NewGuid(), other.Id, "Y");
        var other3 = new CategoryRef(Guid.NewGuid(), other2.Id, "Z");
        var tree = new CategoryTree([root, b, c, other, other2, other3]);

        // B has height 2: under Z (depth 3) it would reach level 5.
        Assert.Equal(ErrorCodes.CategoryDepthExceeded, tree.CheckAttach(b.Id, other3.Id).Error.Code);
        Assert.True(tree.CheckAttach(b.Id, other2.Id).IsSuccess);
    }

    [Fact]
    public void A_category_cannot_move_under_its_descendants()
    {
        var (tree, ids) = Chain(3);
        Assert.True(tree.CheckAttach(ids[0], ids[2]).IsFailure);
        Assert.True(tree.CheckAttach(ids[0], ids[0]).IsFailure);
    }

    [Fact]
    public void Paths_and_resolution_use_names_case_insensitively()
    {
        var (tree, ids) = Chain(3);
        Assert.Equal("N1 > N2 > N3", tree.PathOf(ids[2]));
        Assert.Equal((ids[1], 2), tree.Resolve(["n1", "N2"]));
        Assert.Equal((ids[0], 1), tree.Resolve(["N1", "nope", "x"]));
    }
}

public sealed class ProductRulesTests
{
    private static Product NewProduct(bool allowZero = false, SellBy sellBy = SellBy.Unit, string? uom = null) =>
        Product.Create(new ProductDraft(null, null, "Gaseosa", null, null, null, true, sellBy, uom, allowZero, false, false, null)).Value;

    [Fact]
    public void Weight_products_need_a_weight_unit()
    {
        Assert.True(Product.Create(new ProductDraft(null, null, "Queso", null, null, null, true, SellBy.Weight, "unit", false, false, false, null)).IsFailure);
        Assert.Equal("kg", NewProduct(sellBy: SellBy.Weight).Uom);
        Assert.Equal("L", NewProduct(sellBy: SellBy.Weight, uom: "l").Uom);
    }

    [Fact]
    public void Archive_and_restore_are_idempotent_and_raise_events()
    {
        var product = NewProduct();
        product.Archive();
        product.Archive();
        Assert.Single(product.DomainEvents.OfType<ProductArchivedDomainEvent>());
        Assert.Equal(ItemStatus.Archived, product.Status);

        product.Restore();
        Assert.Equal(ItemStatus.Active, product.Status);
    }

    [Fact]
    public void Zero_price_needs_allow_zero_price()
    {
        Assert.Equal(ErrorCodes.ZeroPriceNotAllowed, ProductVariant.CreateDefault(Guid.NewGuid(), "A-1", 0m, 0m, false, null).Error.Code);
        Assert.True(ProductVariant.CreateDefault(Guid.NewGuid(), "A-1", 0m, 0m, true, null).IsSuccess);
        Assert.True(ProductVariant.CreateDefault(Guid.NewGuid(), "A-1", -1m, 0m, true, null).IsFailure);
    }

    [Fact]
    public void Changing_the_price_records_history_and_raises_an_event()
    {
        var variant = ProductVariant.CreateDefault(Guid.NewGuid(), "BEB-0042", 3500m, 2100m, false, null).Value;
        var user = Guid.NewGuid();

        var entry = variant.ChangePrice(3800m, null, false, "inflation", user, DateTimeOffset.UnixEpoch).Value;

        Assert.NotNull(entry);
        Assert.Equal((3500m, 3800m, 2100m, 2100m, user, "inflation"), (entry.OldPrice, entry.NewPrice, entry.OldCost, entry.NewCost, entry.ChangedBy, entry.Reason));
        Assert.Equal(3800m, variant.Price);
        Assert.Equal(3800m, variant.DomainEvents.OfType<VariantPriceChangedDomainEvent>().Single().NewPrice);
    }

    [Fact]
    public void An_unchanged_price_writes_nothing()
    {
        var variant = ProductVariant.CreateDefault(Guid.NewGuid(), "A-1", 10m, 5m, false, null).Value;
        Assert.Null(variant.ChangePrice(10m, 5m, false, null, null, DateTimeOffset.UnixEpoch).Value);
        Assert.Empty(variant.DomainEvents);
    }

    [Fact]
    public void Cost_changes_are_history_too()
    {
        var variant = ProductVariant.CreateDefault(Guid.NewGuid(), "A-1", 10m, 5m, false, null).Value;
        Assert.NotNull(variant.ChangePrice(10m, 6m, false, null, null, DateTimeOffset.UnixEpoch).Value);
        Assert.Equal(6m, variant.Cost);
    }

    [Fact]
    public void Barcode_sets_are_diffed_and_duplicates_rejected()
    {
        var variant = ProductVariant.CreateDefault(Guid.NewGuid(), "A-1", 10m, 5m, false, null).Value;
        var ean = Barcode.Create("7702004003508").Value;
        var internalCode = Barcode.Create("2012345", BarcodeSymbology.Internal).Value;

        Assert.True(variant.SetBarcodes([ean, internalCode]).IsSuccess);
        var keep = variant.Barcodes.Single(barcode => barcode.Code == ean.Value).Id;
        Assert.True(variant.SetBarcodes([ean]).IsSuccess);

        Assert.Equal(keep, variant.Barcodes.Single().Id);
        Assert.True(variant.SetBarcodes([ean, ean]).IsFailure);
    }

    [Fact]
    public void Barcode_checksums_are_validated_by_the_shared_kernel()
    {
        Assert.Equal(ErrorCodes.BarcodeChecksumInvalid, Barcode.Create("7702004003509").Error.Code);
    }

    [Fact]
    public void An_import_job_can_be_applied_once_and_only_from_validated()
    {
        var job = ImportJob.Upload(ImportMode.Upsert, new ImportOptions(',', false, false), Guid.NewGuid());
        Assert.Equal(ErrorCodes.JobNotValidated, job.RequestApply().Error.Code);

        job.BeginValidation(DateTimeOffset.UnixEpoch);
        job.CompleteValidation(new ImportCounts(10, 10, 0, 0, 5, 5, 0), null);
        Assert.True(job.RequestApply().IsSuccess);
        Assert.Equal(ErrorCodes.JobAlreadyApplied, job.RequestApply().Error.Code);
    }
}
