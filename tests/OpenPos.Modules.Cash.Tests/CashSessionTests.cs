// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Tests;

public sealed class CashSessionTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 14, 0, 0, TimeSpan.Zero);
    private static readonly Guid Cashier = Guid.CreateVersion7();
    private static readonly Guid Supervisor = Guid.CreateVersion7();

    private static RegisterCashSettings Settings(decimal tolerance = 2000m, decimal openingThreshold = 0m) =>
        RegisterCashSettings.Create(Guid.CreateVersion7(), false, true, openingThreshold, tolerance, 500000m).Value;

    private static CashSession Open(decimal openingFloat = 100000m, decimal? suggested = null, string? note = null, RegisterCashSettings? settings = null) =>
        CashSession.Open(null, Guid.CreateVersion7(), Guid.CreateVersion7(), 1, Cashier, Now, openingFloat, null, suggested, note, settings ?? Settings()).Value;

    private static CashSession Closing(decimal counted = 249000m, decimal floatLeft = 50000m)
    {
        var session = Open();
        Assert.True(session.StartClosing(Cashier, Now).IsSuccess);
        Assert.True(session.Declare(Cashier, Now, counted, null, [], floatLeft, 250000m).IsSuccess);
        return session;
    }

    [Fact]
    public void Opening_snapshots_the_register_settings()
    {
        var settings = RegisterCashSettings.Create(Guid.CreateVersion7(), true, false, 0m, 3500m, null).Value;

        var session = Open(settings: settings);

        Assert.Equal(SessionStatus.Open, session.Status);
        Assert.True(session.AllowShared);
        Assert.False(session.BlindClose);
        Assert.Equal(3500m, session.ClosingTolerance);
        Assert.Equal(Cashier, session.OpenedBy);
        Assert.Equal(100000m, session.OpeningFloat);
    }

    [Fact]
    public void A_float_that_differs_from_the_suggested_one_needs_a_note()
    {
        var result = CashSession.Open(null, Guid.NewGuid(), Guid.NewGuid(), 2, Cashier, Now, 80000m, null, 100000m, null, Settings());

        Assert.True(result.IsFailure);
        Assert.Equal("OPENING_NOTE_REQUIRED", result.Error.Code);
        Assert.True(CashSession.Open(null, Guid.NewGuid(), Guid.NewGuid(), 2, Cashier, Now, 80000m, null, 100000m, "Se llevaron 20000 para cambio", Settings()).IsSuccess);
    }

    [Fact]
    public void A_difference_within_the_opening_threshold_needs_no_note()
    {
        Assert.True(CashSession.Open(null, Guid.NewGuid(), Guid.NewGuid(), 2, Cashier, Now, 99000m, null, 100000m, null, Settings(openingThreshold: 5000m)).IsSuccess);
        Assert.True(CashSession.Open(null, Guid.NewGuid(), Guid.NewGuid(), 2, Cashier, Now, 90000m, null, 100000m, null, Settings(openingThreshold: 5000m)).IsFailure);
        Assert.True(CashSession.Open(null, Guid.NewGuid(), Guid.NewGuid(), 2, Cashier, Now, 100000m, null, 100000m, null, Settings()).IsSuccess);
    }

    [Fact]
    public void The_opening_breakdown_must_add_up_to_the_float()
    {
        var breakdown = CashBreakdown.Create([(50000m, 2)]).Value;

        Assert.Equal("BREAKDOWN_MISMATCH", CashSession.Open(null, Guid.NewGuid(), Guid.NewGuid(), 1, Cashier, Now, 90000m, breakdown, null, null, Settings()).Error.Code);
        Assert.True(CashSession.Open(null, Guid.NewGuid(), Guid.NewGuid(), 1, Cashier, Now, 100000m, breakdown, null, null, Settings()).IsSuccess);
    }

    [Fact]
    public void Start_closing_moves_an_open_session_to_closing_once()
    {
        var session = Open();

        Assert.True(session.StartClosing(Cashier, Now).IsSuccess);
        Assert.Equal(SessionStatus.Closing, session.Status);
        Assert.Equal("SESSION_NOT_OPEN", session.StartClosing(Cashier, Now).Error.Code);
        Assert.Equal("SESSION_NOT_OPEN", session.EnsureOpen().Error.Code);
    }

    [Fact]
    public void Declare_needs_a_closing_session_and_can_be_repeated()
    {
        var session = Open();
        Assert.Equal("SESSION_NOT_CLOSING", session.Declare(Cashier, Now, 1000m, null, [], 0m, 1000m).Error.Code);

        session.StartClosing(Cashier, Now);
        var first = session.Declare(Cashier, Now, 249000m, null, [], 50000m, 250000m);
        var second = session.Declare(Cashier, Now, 250000m, null, [], 50000m, 250000m);

        Assert.Equal(-1000m, first.Value.Difference);
        Assert.Equal(0m, second.Value.Difference);
        Assert.Equal(250000m, session.CountedCash);
    }

    [Fact]
    public void Declare_validates_the_float_left_and_the_breakdown()
    {
        var session = Open();
        session.StartClosing(Cashier, Now);

        Assert.True(session.Declare(Cashier, Now, 100000m, null, [], 150000m, 100000m).IsFailure);
        Assert.Equal("BREAKDOWN_MISMATCH", session.Declare(Cashier, Now, 100000m, CashBreakdown.Create([(50000m, 1)]).Value, [], 0m, 100000m).Error.Code);
        Assert.True(session.Declare(Cashier, Now, 100000m, null, [new MethodCount(Guid.Empty, 1m), new MethodCount(Guid.Empty, 2m)], 0m, 100000m).IsFailure);
        Assert.True(session.Declare(Cashier, Now, 100000m, null, [new MethodCount(Guid.NewGuid(), -1m)], 0m, 100000m).IsFailure);
    }

    [Fact]
    public void Closing_without_a_declaration_is_not_declared()
    {
        var session = Open();
        session.StartClosing(Cashier, Now);

        Assert.Equal("NOT_DECLARED", session.Close(Cashier, Now, 100000m, null, null).Error.Code);
    }

    [Fact]
    public void A_shortage_within_the_tolerance_closes_without_approval()
    {
        var session = Closing(counted: 249000m);

        var closed = session.Close(Cashier, Now, 250000m, null, null);

        Assert.True(closed.IsSuccess);
        Assert.Equal(SessionStatus.Closed, session.Status);
        Assert.Equal(-1000m, session.CashDifference);
        Assert.Equal(250000m, session.ExpectedCash);
        Assert.Null(session.ApprovedBy);
        Assert.Equal(Cashier, session.ClosedBy);
    }

    [Fact]
    public void A_shortage_beyond_the_tolerance_needs_a_note_and_an_approver()
    {
        var session = Closing(counted: 235000m);

        Assert.Equal("DIFFERENCE_APPROVAL_REQUIRED", session.Close(Cashier, Now, 250000m, null, null).Error.Code);
        Assert.Equal("REASON_REQUIRED", session.Close(Cashier, Now, 250000m, null, Supervisor).Error.Code);
        Assert.Equal(SessionStatus.Closing, session.Status);

        var closed = session.Close(Cashier, Now, 250000m, "Billete roto", Supervisor);

        Assert.True(closed.IsSuccess);
        Assert.True(closed.Value.OutOfTolerance);
        Assert.Equal(-15000m, session.CashDifference);
        Assert.Equal(Supervisor, session.ApprovedBy);
        Assert.Equal("Billete roto", session.ClosingNote);
    }

    [Fact]
    public void A_closed_session_is_immutable()
    {
        var session = Closing();
        Assert.True(session.Close(Cashier, Now, 250000m, null, null).IsSuccess);

        Assert.True(session.StartClosing(Cashier, Now).IsFailure);
        Assert.Equal("SESSION_NOT_CLOSING", session.CancelClosing().Error.Code);
        Assert.Equal("SESSION_NOT_CLOSING", session.Declare(Cashier, Now, 1m, null, [], 0m, 1m).Error.Code);
        Assert.Equal("SESSION_NOT_CLOSING", session.Close(Cashier, Now, 250000m, null, null).Error.Code);
        Assert.True(session.EnsureOpen().IsFailure);
    }

    [Fact]
    public void Cancelling_the_closing_reopens_the_session_and_forgets_the_declaration()
    {
        var session = Closing();

        Assert.True(session.CancelClosing().IsSuccess);

        Assert.Equal(SessionStatus.Open, session.Status);
        Assert.False(session.IsDeclared);
        Assert.Null(session.CountedCash);
        Assert.Null(session.FloatLeft);
        Assert.Equal("SESSION_NOT_CLOSING", Open().CancelClosing().Error.Code);
    }

    [Fact]
    public void A_released_session_stays_open_without_a_holder_until_someone_takes_it()
    {
        var session = Open();
        var next = Guid.CreateVersion7();

        Assert.Equal(Cashier, session.HolderId);
        Assert.Equal("SESSION_NOT_RELEASED", session.Claim(next).Error.Code);
        Assert.True(session.Release().IsSuccess);
        Assert.Equal(SessionStatus.Open, session.Status);
        Assert.True(session.IsReleased);
        Assert.Null(session.HolderId);
        Assert.Equal("SESSION_ALREADY_RELEASED", session.Release().Error.Code);

        Assert.True(session.Claim(next).IsSuccess);
        Assert.Equal(next, session.HolderId);
        Assert.Equal(Cashier, session.OpenedBy);
        Assert.False(session.IsReleased);
    }

    [Fact]
    public void Only_an_open_session_can_be_released()
    {
        var session = Open();
        session.StartClosing(Cashier, Now);

        Assert.Equal("SESSION_NOT_OPEN", session.Release().Error.Code);
    }
}
