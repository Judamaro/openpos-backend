// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Modules.Catalog.Domain;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.ValueObjects;

namespace OpenPos.Modules.Catalog.Tests;

public sealed class SkuAndPrefixTests
{
    [Theory]
    [InlineData("Bebidas", "BEB")]
    [InlineData("Café y té", "CAF")]
    [InlineData("Ñandú", "NAN")]
    [InlineData("123", "CAT")]
    [InlineData("", "CAT")]
    public void Prefix_comes_from_the_first_letters_of_the_name(string name, string expected) => CodePrefix.FromName(name).ShouldBe(expected);

    [Fact]
    public void Explicit_prefixes_are_normalized() => CodePrefix.Normalize(" be-b1 ").ShouldBe("BEB1");

    [Theory]
    [InlineData("BEB", 42, "BEB-0042")]
    [InlineData("BEB", 12345, "BEB-12345")]
    [InlineData("", 1, "GEN-0001")]
    public void Generated_skus_use_four_digit_sequences(string prefix, long n, string expected) => SkuFormat.Format(prefix, n).ShouldBe(expected);
}

public sealed class TaxPeriodTests
{
    private static DateOnly D(string text) => DateOnly.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void Consecutive_periods_do_not_overlap()
    {
        var until = new TaxPeriod(null, D("2026-12-31"));
        var from = new TaxPeriod(D("2027-01-01"), null);

        until.Overlaps(from).ShouldBeFalse();
        from.Overlaps(until).ShouldBeFalse();
    }

    [Fact]
    public void Sharing_a_day_overlaps() => new TaxPeriod(null, D("2027-01-01")).Overlaps(new TaxPeriod(D("2027-01-01"), null)).ShouldBeTrue();

    [Fact]
    public void Two_open_periods_overlap() => new TaxPeriod(null, null).Overlaps(new TaxPeriod(D("2030-01-01"), null)).ShouldBeTrue();

    [Fact]
    public void Contains_is_inclusive_on_both_ends()
    {
        var period = new TaxPeriod(D("2026-01-01"), D("2026-12-31"));
        period.Contains(D("2026-01-01")).ShouldBeTrue();
        period.Contains(D("2026-12-31")).ShouldBeTrue();
        period.Contains(D("2027-01-01")).ShouldBeFalse();
    }

    [Fact]
    public void An_inverted_period_is_rejected() => TaxPeriod.Create(D("2027-01-01"), D("2026-01-01")).IsFailure.ShouldBeTrue();

    [Fact]
    public void Overlap_is_checked_within_the_lineage_only()
    {
        var iva19 = TaxRate.Create("IVA", TaxRateType.Percent, 19, false, "01", null, D("2026-12-31")).Value;
        var iva20 = TaxRate.Create("iva", TaxRateType.Percent, 20, false, "01", D("2027-01-01"), null).Value;
        var iva20Early = TaxRate.Create("IVA", TaxRateType.Percent, 20, false, "01", D("2026-06-01"), null).Value;
        var inc = TaxRate.Create("INC", TaxRateType.Percent, 8, false, "04", null, null).Value;

        TaxRate.EnsureNoOverlap(iva20, [iva19, inc]).IsSuccess.ShouldBeTrue();
        TaxRate.EnsureNoOverlap(iva20Early, [iva19]).Error.Code.ShouldBe(ErrorCodes.RatePeriodOverlap);
        TaxRate.EnsureNoOverlap(inc, [iva19]).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Inactive_rates_do_not_block_and_are_not_valid()
    {
        var old = TaxRate.Create("IVA", TaxRateType.Percent, 19, false, "01", null, null).Value;
        old.Update(new TaxRatePatch(Status: TaxStatus.Inactive));
        var next = TaxRate.Create("IVA", TaxRateType.Percent, 20, false, "01", null, null).Value;

        TaxRate.EnsureNoOverlap(next, [old]).IsSuccess.ShouldBeTrue();
        old.IsValidOn(D("2026-01-01")).ShouldBeFalse();
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(101, false)]
    [InlineData(19.1234567, false)]
    [InlineData(0, true)]
    [InlineData(19.5, true)]
    public void Percent_rates_are_validated(double rate, bool ok) =>
        TaxRate.Create("X", TaxRateType.Percent, (decimal)rate, false, null, null, null).IsSuccess.ShouldBe(ok);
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
        TaxProfileResolution.Resolve(product, Leaf, Tree(Guid.NewGuid(), null, Guid.NewGuid()), Guid.NewGuid()).ShouldBe((product, TaxSource.Product));
    }

    [Fact]
    public void Own_category_comes_before_ancestors()
    {
        var own = Guid.NewGuid();
        TaxProfileResolution.Resolve(null, Leaf, Tree(Guid.NewGuid(), Guid.NewGuid(), own), null).ShouldBe((own, TaxSource.Category));
    }

    [Fact]
    public void The_nearest_ancestor_is_reported_as_parent_category()
    {
        var parent = Guid.NewGuid();
        TaxProfileResolution.Resolve(null, Leaf, Tree(Guid.NewGuid(), parent, null), null).ShouldBe((parent, TaxSource.ParentCategory));
    }

    [Fact]
    public void The_default_is_the_last_resort()
    {
        var fallback = Guid.NewGuid();
        TaxProfileResolution.Resolve(null, Leaf, Tree(null, null, null), fallback).ShouldBe((fallback, TaxSource.Default));
        TaxProfileResolution.Resolve(null, null, Tree(null, null, null), fallback).ShouldBe((fallback, TaxSource.Default));
        TaxProfileResolution.Resolve(null, null, Tree(null, null, null), null).ShouldBeNull();
    }

    [Fact]
    public void The_business_calendar_uses_the_local_date()
    {
        // 2027-01-01 00:05 in Bogota (UTC-5) is 05:05 UTC; 2026-12-31 23:55 local is still the old year.
        BusinessCalendar.LocalDate(new DateTimeOffset(2027, 1, 1, 5, 5, 0, TimeSpan.Zero), "America/Bogota").ShouldBe(new DateOnly(2027, 1, 1));
        BusinessCalendar.LocalDate(new DateTimeOffset(2027, 1, 1, 4, 55, 0, TimeSpan.Zero), "America/Bogota").ShouldBe(new DateOnly(2026, 12, 31));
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
        three.CheckAttach(null, threeIds[2]).IsSuccess.ShouldBeTrue();

        var (four, fourIds) = Chain(4);
        four.CheckAttach(null, fourIds[3]).Error.Code.ShouldBe(ErrorCodes.CategoryDepthExceeded);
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
        tree.CheckAttach(b.Id, other3.Id).Error.Code.ShouldBe(ErrorCodes.CategoryDepthExceeded);
        tree.CheckAttach(b.Id, other2.Id).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void A_category_cannot_move_under_its_descendants()
    {
        var (tree, ids) = Chain(3);
        tree.CheckAttach(ids[0], ids[2]).IsFailure.ShouldBeTrue();
        tree.CheckAttach(ids[0], ids[0]).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Paths_and_resolution_use_names_case_insensitively()
    {
        var (tree, ids) = Chain(3);
        tree.PathOf(ids[2]).ShouldBe("N1 > N2 > N3");
        tree.Resolve(["n1", "N2"]).ShouldBe((ids[1], 2));
        tree.Resolve(["N1", "nope", "x"]).ShouldBe((ids[0], 1));
    }
}

public sealed class ProductRulesTests
{
    private static Product NewProduct(bool allowZero = false, SellBy sellBy = SellBy.Unit, string? uom = null) =>
        Product.Create(new ProductDraft(null, null, "Gaseosa", null, null, null, true, sellBy, uom, allowZero, false, false, null)).Value;

    [Fact]
    public void Weight_products_need_a_weight_unit()
    {
        Product.Create(new ProductDraft(null, null, "Queso", null, null, null, true, SellBy.Weight, "unit", false, false, false, null)).IsFailure.ShouldBeTrue();
        NewProduct(sellBy: SellBy.Weight).Uom.ShouldBe("kg");
        NewProduct(sellBy: SellBy.Weight, uom: "l").Uom.ShouldBe("L");
    }

    [Fact]
    public void Archive_and_restore_are_idempotent_and_raise_events()
    {
        var product = NewProduct();
        product.Archive();
        product.Archive();
        product.DomainEvents.OfType<ProductArchivedDomainEvent>().Count().ShouldBe(1);
        product.Status.ShouldBe(ItemStatus.Archived);

        product.Restore();
        product.Status.ShouldBe(ItemStatus.Active);
    }

    [Fact]
    public void Zero_price_needs_allow_zero_price()
    {
        ProductVariant.CreateDefault(Guid.NewGuid(), "A-1", 0m, 0m, false, null).Error.Code.ShouldBe(ErrorCodes.ZeroPriceNotAllowed);
        ProductVariant.CreateDefault(Guid.NewGuid(), "A-1", 0m, 0m, true, null).IsSuccess.ShouldBeTrue();
        ProductVariant.CreateDefault(Guid.NewGuid(), "A-1", -1m, 0m, true, null).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Changing_the_price_records_history_and_raises_an_event()
    {
        var variant = ProductVariant.CreateDefault(Guid.NewGuid(), "BEB-0042", 3500m, 2100m, false, null).Value;
        var user = Guid.NewGuid();

        var entry = variant.ChangePrice(3800m, null, false, "inflation", user, DateTimeOffset.UnixEpoch).Value;

        entry.ShouldNotBeNull();
        (entry.OldPrice, entry.NewPrice, entry.OldCost, entry.NewCost, entry.ChangedBy, entry.Reason).ShouldBe((3500m, 3800m, 2100m, 2100m, user, "inflation"));
        variant.Price.ShouldBe(3800m);
        variant.DomainEvents.OfType<VariantPriceChangedDomainEvent>().Single().NewPrice.ShouldBe(3800m);
    }

    [Fact]
    public void An_unchanged_price_writes_nothing()
    {
        var variant = ProductVariant.CreateDefault(Guid.NewGuid(), "A-1", 10m, 5m, false, null).Value;
        variant.ChangePrice(10m, 5m, false, null, null, DateTimeOffset.UnixEpoch).Value.ShouldBeNull();
        variant.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Cost_changes_are_history_too()
    {
        var variant = ProductVariant.CreateDefault(Guid.NewGuid(), "A-1", 10m, 5m, false, null).Value;
        variant.ChangePrice(10m, 6m, false, null, null, DateTimeOffset.UnixEpoch).Value.ShouldNotBeNull();
        variant.Cost.ShouldBe(6m);
    }

    [Fact]
    public void Barcode_sets_are_diffed_and_duplicates_rejected()
    {
        var variant = ProductVariant.CreateDefault(Guid.NewGuid(), "A-1", 10m, 5m, false, null).Value;
        var ean = Barcode.Create("7702004003508").Value;
        var internalCode = Barcode.Create("2012345", BarcodeSymbology.Internal).Value;

        variant.SetBarcodes([ean, internalCode]).IsSuccess.ShouldBeTrue();
        var keep = variant.Barcodes.Single(b => b.Code == ean.Value).Id;
        variant.SetBarcodes([ean]).IsSuccess.ShouldBeTrue();

        variant.Barcodes.Single().Id.ShouldBe(keep);
        variant.SetBarcodes([ean, ean]).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Barcode_checksums_are_validated_by_the_shared_kernel()
    {
        Barcode.Create("7702004003509").Error.Code.ShouldBe(ErrorCodes.BarcodeChecksumInvalid);
    }

    [Fact]
    public void An_import_job_can_be_applied_once_and_only_from_validated()
    {
        var job = ImportJob.Upload(ImportMode.Upsert, new ImportOptions(',', false, false), Guid.NewGuid());
        job.RequestApply().Error.Code.ShouldBe(ErrorCodes.JobNotValidated);

        job.BeginValidation(DateTimeOffset.UnixEpoch);
        job.CompleteValidation(new ImportCounts(10, 10, 0, 0, 5, 5, 0), null);
        job.RequestApply().IsSuccess.ShouldBeTrue();
        job.RequestApply().Error.Code.ShouldBe(ErrorCodes.JobAlreadyApplied);
    }
}
