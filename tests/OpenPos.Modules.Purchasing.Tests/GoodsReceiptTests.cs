// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Tests;

public sealed class GoodsReceiptTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private static GoodsReceipt DirectDraft(decimal quantity = 5m) =>
        GoodsReceipt.CreateDirect(Guid.CreateVersion7(), 3, Guid.NewGuid(), Guid.NewGuid(), "F-1", Now, null, [new ReceiptLineDraft(Guid.NewGuid(), quantity, 1000m)], 0, RoundingMode.HalfUp).Value;

    [Fact]
    public void Format_PadsTheNumber()
    {
        Assert.Equal("GR-000003", GoodsReceipt.Format(3));
    }

    [Fact]
    public void CreateDirect_ComputesTheTotal()
    {
        Assert.Equal(5000m, DirectDraft().Total);
    }

    [Fact]
    public void CreateForOrder_TakesSupplierBranchAndOrderCost()
    {
        var order = PurchaseOrderTests.Approved(new PurchaseLineDraft(Guid.NewGuid(), 10, 1200m));

        var receipt = GoodsReceipt.CreateForOrder(Guid.CreateVersion7(), 1, order, null, Now, null, [new OrderReceiptLineDraft(order.Lines[0].Id, 4, null)], 0, RoundingMode.HalfUp).Value;

        Assert.Equal(order.SupplierId, receipt.SupplierId);
        Assert.Equal(order.BranchId, receipt.BranchId);
        Assert.Equal(1200m, receipt.ReceivedLines()[0].UnitCost);
        Assert.Equal(4800m, receipt.Total);
    }

    [Fact]
    public void CreateForOrder_FailsWhenTheOrderIsNotReceivable()
    {
        var order = PurchaseOrderTests.Draft();

        var result = GoodsReceipt.CreateForOrder(Guid.CreateVersion7(), 1, order, null, Now, null, [new OrderReceiptLineDraft(order.Lines[0].Id, 1, null)], 0, RoundingMode.HalfUp);

        Assert.Equal(ErrorCodes.PoNotReceivable, result.Error.Code);
    }

    [Fact]
    public void CreateForOrder_RejectsUnknownLines()
    {
        var order = PurchaseOrderTests.Approved();

        Assert.True(GoodsReceipt.CreateForOrder(Guid.CreateVersion7(), 1, order, null, Now, null, [new OrderReceiptLineDraft(Guid.NewGuid(), 1, null)], 0, RoundingMode.HalfUp).IsFailure);
    }

    [Fact]
    public void Post_MovesDraftToPostedOnce()
    {
        var receipt = DirectDraft();
        var by = Guid.NewGuid();

        Assert.True(receipt.Post(by, null, Now).IsSuccess);
        Assert.Equal(ReceiptStatus.Posted, receipt.Status);
        Assert.Equal(by, receipt.PostedBy);
        Assert.Equal(ErrorCodes.ReceiptNotEditable, receipt.Post(by, null, Now).Error.Code);
    }

    [Fact]
    public void Post_NeedsAtLeastOneQuantity()
    {
        var receipt = DirectDraft(0m);

        Assert.True(receipt.Post(Guid.NewGuid(), null, Now).IsFailure);
        Assert.Empty(receipt.ReceivedLines());
    }

    [Fact]
    public void Cancel_OnlyWhileDraft()
    {
        var draft = DirectDraft();
        var posted = DirectDraft();
        posted.Post(Guid.NewGuid(), null, Now);

        Assert.True(draft.Cancel(Now).IsSuccess);
        Assert.Equal(ReceiptStatus.Cancelled, draft.Status);
        Assert.Equal(ErrorCodes.ReceiptNotEditable, posted.Cancel(Now).Error.Code);
    }

    [Fact]
    public void ReplaceDirectLines_RejectsDuplicatedVariantsAndBadCosts()
    {
        var receipt = DirectDraft();
        var variant = Guid.NewGuid();

        Assert.True(receipt.ReplaceDirectLines([new(variant, 1, 1), new(variant, 2, 1)], 0, RoundingMode.HalfUp, Now).IsFailure);
        Assert.True(receipt.ReplaceDirectLines([new(variant, 1, -1)], 0, RoundingMode.HalfUp, Now).IsFailure);
        Assert.True(receipt.ReplaceDirectLines([new(variant, 2, 10)], 0, RoundingMode.HalfUp, Now).IsSuccess);
        Assert.Equal(20m, receipt.Total);
    }
}
