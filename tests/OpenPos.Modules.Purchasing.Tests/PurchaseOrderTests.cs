// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Tests;

public sealed class PurchaseOrderTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid User = Guid.NewGuid();

    internal static PurchaseOrder Draft(params PurchaseLineDraft[] lines) =>
        PurchaseOrder.Create(Guid.CreateVersion7(), 7, Guid.NewGuid(), Guid.NewGuid(), null, null, "COP", 0, RoundingMode.HalfUp, lines.Length == 0 ? [new PurchaseLineDraft(Guid.NewGuid(), 10, 1000m)] : lines).Value;

    internal static PurchaseOrder Approved(params PurchaseLineDraft[] lines)
    {
        var order = Draft(lines);
        order.Approve(User, Now);
        return order;
    }

    [Fact]
    public void Format_PadsTheNumber()
    {
        Assert.Equal("PO-000007", PurchaseOrder.Format(7));
    }

    [Fact]
    public void TotalOf_RoundsTheSumOnce()
    {
        var total = PurchaseOrder.TotalOf([(1m, 0.4m), (1m, 0.4m), (1m, 0.4m)], 0, RoundingMode.HalfUp);

        Assert.Equal(1m, total); // 1.2 rounded once, not 0 + 0 + 0
    }

    [Fact]
    public void Create_SetsDraftAndSubtotal()
    {
        var order = Draft(new PurchaseLineDraft(Guid.NewGuid(), 3, 1500m));

        Assert.Equal(PurchaseOrderStatus.Draft, order.Status);
        Assert.Equal(4500m, order.Subtotal);
    }

    [Fact]
    public void Create_RejectsNoLinesDuplicatesAndBadQuantities()
    {
        var variant = Guid.NewGuid();

        Assert.True(PurchaseOrder.Create(Guid.NewGuid(), 1, Guid.NewGuid(), Guid.NewGuid(), null, null, "COP", 0, RoundingMode.HalfUp, []).IsFailure);
        Assert.True(PurchaseOrder.Create(Guid.NewGuid(), 1, Guid.NewGuid(), Guid.NewGuid(), null, null, "COP", 0, RoundingMode.HalfUp, [new(variant, 1, 1), new(variant, 2, 1)]).IsFailure);
        Assert.True(PurchaseOrder.Create(Guid.NewGuid(), 1, Guid.NewGuid(), Guid.NewGuid(), null, null, "COP", 0, RoundingMode.HalfUp, [new(variant, 0, 1)]).IsFailure);
        Assert.True(PurchaseOrder.Create(Guid.NewGuid(), 1, Guid.NewGuid(), Guid.NewGuid(), null, null, "COP", 0, RoundingMode.HalfUp, [new(variant, 1.0001m, 1)]).IsFailure);
        Assert.True(PurchaseOrder.Create(Guid.NewGuid(), 1, Guid.NewGuid(), Guid.NewGuid(), null, null, "COP", 0, RoundingMode.HalfUp, [new(variant, 1, -1)]).IsFailure);
    }

    [Fact]
    public void Approve_OnlyFromDraft()
    {
        var order = Draft();

        Assert.True(order.Approve(User, Now).IsSuccess);
        Assert.Equal(PurchaseOrderStatus.Approved, order.Status);
        Assert.Equal(ErrorCodes.PoNotEditable, order.Approve(User, Now).Error.Code);
    }

    [Fact]
    public void ReplaceLines_OnlyInDraft()
    {
        var order = Approved();

        Assert.Equal(ErrorCodes.PoNotEditable, order.ReplaceLines([new PurchaseLineDraft(Guid.NewGuid(), 1, 1)], 0, RoundingMode.HalfUp, Now).Error.Code);
    }

    [Fact]
    public void Cancel_WorksFromDraftAndApprovedWithoutReceipts()
    {
        Assert.True(Draft().Cancel(Now).IsSuccess);
        Assert.True(Approved().Cancel(Now).IsSuccess);
    }

    [Fact]
    public void Cancel_FailsOnceSomethingWasReceived()
    {
        var order = Approved();
        order.ApplyReceipt([(order.Lines[0].Id, 1m)]);

        Assert.Equal(ErrorCodes.PoNotEditable, order.Cancel(Now).Error.Code);
    }

    [Fact]
    public void Close_NeedsApprovedOrPartiallyReceived()
    {
        var order = Approved();
        order.ApplyReceipt([(order.Lines[0].Id, 4m)]);

        Assert.Equal(ErrorCodes.PoNotEditable, Draft().Close(User, Now).Error.Code);
        Assert.True(order.Close(User, Now).IsSuccess);
        Assert.Equal(PurchaseOrderStatus.Closed, order.Status);
        Assert.False(order.IsReceivable);
    }

    [Fact]
    public void ApplyReceipt_MovesThroughPartialToReceived()
    {
        var order = Approved();
        var line = order.Lines[0].Id;

        order.ApplyReceipt([(line, 4m)]);
        Assert.Equal(PurchaseOrderStatus.PartiallyReceived, order.Status);
        Assert.Equal(6m, order.Lines[0].Pending);

        order.ApplyReceipt([(line, 6m)]);
        Assert.Equal(PurchaseOrderStatus.Received, order.Status);
    }

    [Fact]
    public void CheckReceipt_ReportsTheExcessOverWhatIsPending()
    {
        var order = Approved();
        var line = order.Lines[0].Id;
        order.ApplyReceipt([(line, 4m)]);

        var within = order.CheckReceipt([(line, 6m)]);
        var over = order.CheckReceipt([(line, 8m)]);

        Assert.Empty(within.Value);
        var excess = Assert.Single(over.Value);
        Assert.Equal(2m, excess.Excess);
        Assert.Equal(6m, excess.Pending);
    }

    [Fact]
    public void CheckReceipt_FailsWhenTheOrderIsNotReceivable()
    {
        var order = Draft();

        Assert.Equal(ErrorCodes.PoNotReceivable, order.CheckReceipt([(order.Lines[0].Id, 1m)]).Error.Code);
    }
}
