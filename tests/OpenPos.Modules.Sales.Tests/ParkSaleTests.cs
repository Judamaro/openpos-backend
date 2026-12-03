// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Tests;

/// <summary>POS-02: park and resume rules of the sale aggregate.</summary>
public sealed class ParkSaleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private static readonly Guid Register = Guid.NewGuid();

    private static Sale NewSale(bool withLine = true)
    {
        var sale = Sale.Create(new NewSale(null, Guid.NewGuid(), Register, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "COP", 0, RoundingMode.HalfUp, false), Now).Value;
        if (withLine)
        {
            Assert.True(sale.AddLine(new LineSpec(Guid.NewGuid(), "SKU-1", "Gaseosa", 1000m, false, SellBy.Unit, null, false, TaxProfileSnapshot.None), 2m, Now).IsSuccess);
        }

        return sale;
    }

    [Fact]
    public void Park_WithLinesAndLabel_ParksAndRecordsWhoAndWhen()
    {
        var sale = NewSale();
        var user = Guid.NewGuid();
        var later = Now.AddMinutes(5);

        var result = sale.Park("  Mesa 4  ", user, 0, later);

        Assert.True(result.IsSuccess);
        Assert.Equal(SaleStatus.Parked, sale.Status);
        Assert.Equal("Mesa 4", sale.ParkedLabel);
        Assert.Equal(user, sale.ParkedBy);
        Assert.Equal(later, sale.ParkedAt);
        Assert.Equal(later, sale.LastActivityAt);
        Assert.False(sale.IsEditable);
    }

    [Fact]
    public void Park_WithoutLabel_StoresNull()
    {
        var sale = NewSale();

        Assert.True(sale.Park("   ", Guid.NewGuid(), 0, Now).IsSuccess);
        Assert.Null(sale.ParkedLabel);
    }

    [Fact]
    public void Park_WithoutLines_ReturnsEmptySale()
    {
        var result = NewSale(false).Park("x", Guid.NewGuid(), 0, Now);

        Assert.Equal(ErrorCodes.EmptySale, result.Error.Code);
    }

    [Fact]
    public void Park_WithLabelOf41Characters_ReturnsValidationFailed()
    {
        var sale = NewSale();

        Assert.True(sale.Park(new string('a', 40), Guid.NewGuid(), 0, Now).IsSuccess);
        var other = NewSale();
        Assert.Equal(ErrorCodes.ValidationFailed, other.Park(new string('a', 41), Guid.NewGuid(), 0, Now).Error.Code);
        Assert.Equal(SaleStatus.Draft, other.Status);
    }

    [Theory]
    [InlineData(19, true)]
    [InlineData(20, false)]
    [InlineData(25, false)]
    public void Park_WithParkedSalesInTheRegister_EnforcesTheLimitOf20(int parked, bool allowed)
    {
        var result = NewSale().Park(null, Guid.NewGuid(), parked, Now);

        Assert.Equal(allowed, result.IsSuccess);
        if (!allowed)
        {
            Assert.Equal(ErrorCodes.ParkedLimitExceeded, result.Error.Code);
        }
    }

    [Fact]
    public void Park_WhenAlreadyParked_ReturnsNotEditable()
    {
        var sale = NewSale();
        sale.Park(null, Guid.NewGuid(), 0, Now);

        Assert.Equal(ErrorCodes.SaleNotEditable, sale.Park(null, Guid.NewGuid(), 0, Now).Error.Code);
    }

    [Fact]
    public void ParkedSale_WhenEdited_ReturnsNotEditable()
    {
        var sale = NewSale();
        sale.Park(null, Guid.NewGuid(), 0, Now);
        var lineId = sale.Lines[0].Id;

        Assert.Equal(ErrorCodes.SaleNotEditable, sale.AddLine(new LineSpec(Guid.NewGuid(), "S", "N", 1m, false, SellBy.Unit, null, false, TaxProfileSnapshot.None), 1m, Now).Error.Code);
        Assert.Equal(ErrorCodes.SaleNotEditable, sale.ChangeQuantity(lineId, 3m, Now).Error.Code);
        Assert.Equal(ErrorCodes.SaleNotEditable, sale.SetNote("x", Now).Error.Code);
        Assert.Equal(ErrorCodes.SaleNotEditable, sale.Discard(Now).Error.Code);
        Assert.Equal(ErrorCodes.SaleNotEditable, sale.Complete("A-1", 0m, 2000m, 0m, Now).Error.Code);
    }

    [Fact]
    public void Resume_FromTheSameRegister_ReturnsDraftWithNewCashierAndKeepsParkedBy()
    {
        var sale = NewSale();
        var parker = Guid.NewGuid();
        var resumer = Guid.NewGuid();
        sale.Park("Mesa 1", parker, 0, Now);
        var total = sale.Total;

        var result = sale.Resume(Register, resumer, Now.AddHours(1));

        Assert.True(result.IsSuccess);
        Assert.Equal(SaleStatus.Draft, sale.Status);
        Assert.Equal(resumer, sale.CashierId);
        Assert.Equal(parker, sale.ParkedBy);
        Assert.Equal(total, sale.Total);
        Assert.True(sale.IsEditable);
        Assert.Equal(Now.AddHours(1), sale.LastActivityAt);
    }

    [Fact]
    public void Resume_FromAnotherRegister_ReturnsRegisterMismatch()
    {
        var sale = NewSale();
        sale.Park(null, Guid.NewGuid(), 0, Now);

        var result = sale.Resume(Guid.NewGuid(), Guid.NewGuid(), Now);

        Assert.Equal(ErrorCodes.SaleRegisterMismatch, result.Error.Code);
        Assert.Equal(SaleStatus.Parked, sale.Status);
    }

    [Fact]
    public void Resume_WhenDraft_ReturnsNotEditable()
    {
        Assert.Equal(ErrorCodes.SaleNotEditable, NewSale().Resume(Register, Guid.NewGuid(), Now).Error.Code);
    }

    [Fact]
    public void DiscardStale_WhenDraftOrParked_Discards()
    {
        var draft = NewSale();
        var parked = NewSale();
        parked.Park(null, Guid.NewGuid(), 0, Now);

        Assert.True(draft.DiscardStale(Now).IsSuccess);
        Assert.True(parked.DiscardStale(Now).IsSuccess);
        Assert.Equal(SaleStatus.Discarded, parked.Status);
        Assert.Equal(ErrorCodes.SaleNotEditable, parked.DiscardStale(Now).Error.Code);
    }
}
