// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Tests;

public sealed class StockTransferTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Centro = Guid.NewGuid();
    private static readonly Guid Norte = Guid.NewGuid();
    private static readonly Guid User = Guid.NewGuid();

    private static StockTransfer Draft(params TransferLineDraft[] lines) =>
        StockTransfer.Create(Guid.CreateVersion7(), 3, Centro, Norte, null, lines).Value;

    private static StockTransfer Dispatched(decimal quantity = 4)
    {
        var transfer = Draft(new TransferLineDraft(Guid.NewGuid(), quantity));
        transfer.Dispatch(User, Now, transfer.Lines.ToDictionary(line => line.Id, _ => 1000m));
        return transfer;
    }

    [Fact]
    public void Format_WithNumber_PadsToSixDigits() => Assert.Equal("TRF-000003", StockTransfer.Format(3));

    [Fact]
    public void Create_WithSameBranch_ReturnsTransferSameBranch()
    {
        var created = StockTransfer.Create(Guid.NewGuid(), 1, Centro, Centro, null, [new TransferLineDraft(Guid.NewGuid(), 1)]);

        Assert.Equal(ErrorCodes.TransferSameBranch, created.Error.Code);
    }

    [Fact]
    public void Create_WithRepeatedVariants_MergesTheirQuantities()
    {
        var variant = Guid.NewGuid();

        var transfer = Draft(new TransferLineDraft(variant, 2), new TransferLineDraft(Guid.NewGuid(), 1), new TransferLineDraft(variant, 3));

        Assert.Equal(2, transfer.Lines.Count);
        Assert.Equal(5m, transfer.Lines.Single(line => line.VariantId == variant).QuantitySent);
        Assert.Equal(TransferStatus.Draft, transfer.Status);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1.2345)]
    public void Create_WithInvalidQuantity_ReturnsInvalidQuantity(double quantity)
    {
        var created = StockTransfer.Create(Guid.NewGuid(), 1, Centro, Norte, null, [new TransferLineDraft(Guid.NewGuid(), (decimal)quantity)]);

        Assert.Equal(ErrorCodes.InvalidQuantity, created.Error.Code);
    }

    [Fact]
    public void Create_WithNoLinesOrMoreThanTheMaximum_ReturnsValidationFailure()
    {
        Assert.True(StockTransfer.Create(Guid.NewGuid(), 1, Centro, Norte, null, []).IsFailure);

        var tooMany = Enumerable.Range(0, StockTransfer.MaxLines + 1).Select(_ => new TransferLineDraft(Guid.NewGuid(), 1)).ToList();
        Assert.Equal(ErrorCodes.ValidationFailed, StockTransfer.Create(Guid.NewGuid(), 1, Centro, Norte, null, tooMany).Error.Code);
    }

    [Fact]
    public void ReplaceLines_WhenDraft_ReplacesThemAndWhenDispatchedIsRejected()
    {
        var transfer = Draft(new TransferLineDraft(Guid.NewGuid(), 1));
        var replacement = Guid.NewGuid();

        Assert.True(transfer.ReplaceLines([new TransferLineDraft(replacement, 9)], Now).IsSuccess);
        Assert.Equal(replacement, Assert.Single(transfer.Lines).VariantId);

        var dispatched = Dispatched();
        Assert.Equal(ErrorCodes.TransferNotEditable, dispatched.ReplaceLines([new TransferLineDraft(replacement, 1)], Now).Error.Code);
    }

    [Fact]
    public void Dispatch_StoresTheExitCostAndMovesToDispatched()
    {
        var transfer = Draft(new TransferLineDraft(Guid.NewGuid(), 4));
        var line = transfer.Lines.Single();

        var result = transfer.Dispatch(User, Now, new Dictionary<Guid, decimal> { [line.Id] = 1000m });

        Assert.True(result.IsSuccess);
        Assert.Equal(TransferStatus.Dispatched, transfer.Status);
        Assert.Equal(1000m, line.UnitCost);
        Assert.Equal(Now, transfer.DispatchedAt);
        Assert.Equal(ErrorCodes.TransferNotEditable, transfer.Dispatch(User, Now, new Dictionary<Guid, decimal>()).Error.Code);
    }

    [Fact]
    public void Cancel_WhenDraft_Succeeds_ButADispatchIsNotCancelled()
    {
        var draft = Draft(new TransferLineDraft(Guid.NewGuid(), 1));

        Assert.True(draft.Cancel(Now).IsSuccess);
        Assert.Equal(TransferStatus.Cancelled, draft.Status);
        Assert.Equal(ErrorCodes.TransferNotEditable, Dispatched().Cancel(Now).Error.Code);
    }

    [Fact]
    public void PlanReceipt_WithNoLines_ReceivesEverythingSent()
    {
        var transfer = Dispatched(4);

        var plan = transfer.PlanReceipt([]).Value;

        Assert.Equal(4m, plan[transfer.Lines.Single().Id]);
    }

    [Fact]
    public void PlanReceipt_WithMoreThanSent_ReturnsTransferOverReceipt()
    {
        var transfer = Dispatched(4);

        var plan = transfer.PlanReceipt([new TransferReceiptDraft(transfer.Lines.Single().Id, 5)]);

        Assert.Equal(ErrorCodes.TransferOverReceipt, plan.Error.Code);
    }

    [Fact]
    public void PlanReceipt_WithNegativeUnknownOrRepeatedLine_ReturnsFailure()
    {
        var transfer = Dispatched(4);
        var lineId = transfer.Lines.Single().Id;

        Assert.Equal(ErrorCodes.InvalidQuantity, transfer.PlanReceipt([new TransferReceiptDraft(lineId, -1)]).Error.Code);
        Assert.Equal(ErrorCodes.ValidationFailed, transfer.PlanReceipt([new TransferReceiptDraft(Guid.NewGuid(), 1)]).Error.Code);
        Assert.Equal(ErrorCodes.ValidationFailed, transfer.PlanReceipt([new TransferReceiptDraft(lineId, 1), new TransferReceiptDraft(lineId, 1)]).Error.Code);
    }

    [Fact]
    public void PlanReceipt_WhenNotDispatched_ReturnsTransferNotEditable() =>
        Assert.Equal(ErrorCodes.TransferNotEditable, Draft(new TransferLineDraft(Guid.NewGuid(), 1)).PlanReceipt([]).Error.Code);

    [Fact]
    public void Receive_WithAShortfall_RecordsTheQuantityShortAndMarksTheDiscrepancy()
    {
        var transfer = Dispatched(4);
        var line = transfer.Lines.Single();
        var plan = transfer.PlanReceipt([new TransferReceiptDraft(line.Id, 3)]).Value;

        var result = transfer.Receive(User, Now, plan);

        Assert.True(result.IsSuccess);
        Assert.Equal(TransferStatus.Received, transfer.Status);
        Assert.Equal(3m, line.QuantityReceived);
        Assert.Equal(1m, line.QuantityShort);
        Assert.True(transfer.HasDiscrepancy);
    }

    [Fact]
    public void Receive_InFull_HasNoDiscrepancyAndCannotBeReceivedTwice()
    {
        var transfer = Dispatched(4);
        var plan = transfer.PlanReceipt([]).Value;

        transfer.Receive(User, Now, plan);

        Assert.False(transfer.HasDiscrepancy);
        Assert.Equal(0m, transfer.Lines.Single().QuantityShort);
        Assert.Equal(ErrorCodes.TransferNotEditable, transfer.Receive(User, Now, plan).Error.Code);
    }
}
