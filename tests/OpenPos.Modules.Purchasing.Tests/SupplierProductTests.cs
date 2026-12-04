// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Tests;

public sealed class SupplierProductTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void MakePreferred_DemotesTheOthersAndTheLastChosenWins()
    {
        var variant = Guid.NewGuid();
        var a = SupplierProduct.Create(Guid.NewGuid(), variant, null, true).Value;
        var b = SupplierProduct.Create(Guid.NewGuid(), variant, null, false).Value;

        var demoted = b.MakePreferred([a]);

        Assert.True(b.IsPreferred);
        Assert.False(a.IsPreferred);
        Assert.Single(demoted);
    }

    [Fact]
    public void MakePreferred_DemotesNothingWhenNoOtherIsPreferred()
    {
        var variant = Guid.NewGuid();
        var a = SupplierProduct.Create(Guid.NewGuid(), variant, null, false).Value;
        var b = SupplierProduct.Create(Guid.NewGuid(), variant, null, false).Value;

        Assert.Empty(a.MakePreferred([b]));
        Assert.True(a.IsPreferred);
    }

    [Fact]
    public void RecordCost_StoresTheLastCostAndInstant()
    {
        var product = SupplierProduct.FromReceipt(Guid.NewGuid(), Guid.NewGuid(), 1000m, Now);

        product.RecordCost(1200m, Now.AddDays(1));

        Assert.Equal(1200m, product.LastCost);
        Assert.Equal(Now.AddDays(1), product.LastCostAt);
        Assert.False(product.IsPreferred);
    }

    [Fact]
    public void Create_RejectsALongSupplierSku()
    {
        Assert.True(SupplierProduct.Create(Guid.NewGuid(), Guid.NewGuid(), new string('x', 200), false).IsFailure);
    }
}
