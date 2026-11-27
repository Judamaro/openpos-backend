// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Modules.Cash.Domain;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Cash.Tests;

public sealed class CashBreakdownTests
{
    private static CashBreakdown Of(params (decimal, int)[] lines) => CashBreakdown.Create(lines).Value;

    [Fact]
    public void The_total_is_the_sum_of_value_times_count() =>
        Of((50000m, 2), (20000m, 1), (1000m, 3)).Total.ShouldBe(123000m);

    [Fact]
    public void Repeated_denominations_are_added_and_zero_counts_dropped()
    {
        var breakdown = Of((1000m, 2), (1000m, 3), (500m, 0));

        breakdown.Counts.Count.ShouldBe(1);
        breakdown.Counts[1000m].ShouldBe(5);
    }

    [Fact]
    public void A_total_that_differs_from_the_sum_is_a_breakdown_mismatch()
    {
        var result = Of((50000m, 2)).VerifyTotal(90000m);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("BREAKDOWN_MISMATCH");
        Of((50000m, 2)).VerifyTotal(100000m).IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-50, 1)]
    [InlineData(1000, -1)]
    public void Invalid_lines_are_rejected(int value, int count) =>
        CashBreakdown.Create([(value, count)]).IsFailure.ShouldBeTrue();
}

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
        session.StartClosing(Cashier, Now).IsSuccess.ShouldBeTrue();
        session.Declare(Cashier, Now, counted, null, [], floatLeft, 250000m).IsSuccess.ShouldBeTrue();
        return session;
    }

    [Fact]
    public void Opening_snapshots_the_register_settings()
    {
        var settings = RegisterCashSettings.Create(Guid.CreateVersion7(), true, false, 0m, 3500m, null).Value;

        var session = Open(settings: settings);

        session.Status.ShouldBe(SessionStatus.Open);
        session.AllowShared.ShouldBeTrue();
        session.BlindClose.ShouldBeFalse();
        session.ClosingTolerance.ShouldBe(3500m);
        session.OpenedBy.ShouldBe(Cashier);
        session.OpeningFloat.ShouldBe(100000m);
    }

    [Fact]
    public void A_float_that_differs_from_the_suggested_one_needs_a_note()
    {
        var result = CashSession.Open(null, Guid.NewGuid(), Guid.NewGuid(), 2, Cashier, Now, 80000m, null, 100000m, null, Settings());

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("OPENING_NOTE_REQUIRED");
        CashSession.Open(null, Guid.NewGuid(), Guid.NewGuid(), 2, Cashier, Now, 80000m, null, 100000m, "Se llevaron 20000 para cambio", Settings()).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void A_difference_within_the_opening_threshold_needs_no_note()
    {
        CashSession.Open(null, Guid.NewGuid(), Guid.NewGuid(), 2, Cashier, Now, 99000m, null, 100000m, null, Settings(openingThreshold: 5000m)).IsSuccess.ShouldBeTrue();
        CashSession.Open(null, Guid.NewGuid(), Guid.NewGuid(), 2, Cashier, Now, 90000m, null, 100000m, null, Settings(openingThreshold: 5000m)).IsFailure.ShouldBeTrue();
        CashSession.Open(null, Guid.NewGuid(), Guid.NewGuid(), 2, Cashier, Now, 100000m, null, 100000m, null, Settings()).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void The_opening_breakdown_must_add_up_to_the_float()
    {
        var breakdown = CashBreakdown.Create([(50000m, 2)]).Value;

        CashSession.Open(null, Guid.NewGuid(), Guid.NewGuid(), 1, Cashier, Now, 90000m, breakdown, null, null, Settings()).Error.Code.ShouldBe("BREAKDOWN_MISMATCH");
        CashSession.Open(null, Guid.NewGuid(), Guid.NewGuid(), 1, Cashier, Now, 100000m, breakdown, null, null, Settings()).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Start_closing_moves_an_open_session_to_closing_once()
    {
        var session = Open();

        session.StartClosing(Cashier, Now).IsSuccess.ShouldBeTrue();
        session.Status.ShouldBe(SessionStatus.Closing);
        session.StartClosing(Cashier, Now).Error.Code.ShouldBe("SESSION_NOT_OPEN");
        session.EnsureOpen().Error.Code.ShouldBe("SESSION_NOT_OPEN");
    }

    [Fact]
    public void Declare_needs_a_closing_session_and_can_be_repeated()
    {
        var session = Open();
        session.Declare(Cashier, Now, 1000m, null, [], 0m, 1000m).Error.Code.ShouldBe("SESSION_NOT_CLOSING");

        session.StartClosing(Cashier, Now);
        var first = session.Declare(Cashier, Now, 249000m, null, [], 50000m, 250000m);
        var second = session.Declare(Cashier, Now, 250000m, null, [], 50000m, 250000m);

        first.Value.Difference.ShouldBe(-1000m);
        second.Value.Difference.ShouldBe(0m);
        session.CountedCash.ShouldBe(250000m);
    }

    [Fact]
    public void Declare_validates_the_float_left_and_the_breakdown()
    {
        var session = Open();
        session.StartClosing(Cashier, Now);

        session.Declare(Cashier, Now, 100000m, null, [], 150000m, 100000m).IsFailure.ShouldBeTrue();
        session.Declare(Cashier, Now, 100000m, CashBreakdown.Create([(50000m, 1)]).Value, [], 0m, 100000m).Error.Code.ShouldBe("BREAKDOWN_MISMATCH");
        session.Declare(Cashier, Now, 100000m, null, [new MethodCount(Guid.Empty, 1m), new MethodCount(Guid.Empty, 2m)], 0m, 100000m).IsFailure.ShouldBeTrue();
        session.Declare(Cashier, Now, 100000m, null, [new MethodCount(Guid.NewGuid(), -1m)], 0m, 100000m).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Closing_without_a_declaration_is_not_declared()
    {
        var session = Open();
        session.StartClosing(Cashier, Now);

        session.Close(Cashier, Now, 100000m, null, null).Error.Code.ShouldBe("NOT_DECLARED");
    }

    [Fact]
    public void A_shortage_within_the_tolerance_closes_without_approval()
    {
        var session = Closing(counted: 249000m);

        var closed = session.Close(Cashier, Now, 250000m, null, null);

        closed.IsSuccess.ShouldBeTrue();
        session.Status.ShouldBe(SessionStatus.Closed);
        session.CashDifference.ShouldBe(-1000m);
        session.ExpectedCash.ShouldBe(250000m);
        session.ApprovedBy.ShouldBeNull();
        session.ClosedBy.ShouldBe(Cashier);
    }

    [Fact]
    public void A_shortage_beyond_the_tolerance_needs_a_note_and_an_approver()
    {
        var session = Closing(counted: 235000m);

        session.Close(Cashier, Now, 250000m, null, null).Error.Code.ShouldBe("DIFFERENCE_APPROVAL_REQUIRED");
        session.Close(Cashier, Now, 250000m, null, Supervisor).Error.Code.ShouldBe("REASON_REQUIRED");
        session.Status.ShouldBe(SessionStatus.Closing);

        var closed = session.Close(Cashier, Now, 250000m, "Billete roto", Supervisor);

        closed.IsSuccess.ShouldBeTrue();
        closed.Value.OutOfTolerance.ShouldBeTrue();
        session.CashDifference.ShouldBe(-15000m);
        session.ApprovedBy.ShouldBe(Supervisor);
        session.ClosingNote.ShouldBe("Billete roto");
    }

    [Fact]
    public void A_closed_session_is_immutable()
    {
        var session = Closing();
        session.Close(Cashier, Now, 250000m, null, null).IsSuccess.ShouldBeTrue();

        session.StartClosing(Cashier, Now).IsFailure.ShouldBeTrue();
        session.CancelClosing().Error.Code.ShouldBe("SESSION_NOT_CLOSING");
        session.Declare(Cashier, Now, 1m, null, [], 0m, 1m).Error.Code.ShouldBe("SESSION_NOT_CLOSING");
        session.Close(Cashier, Now, 250000m, null, null).Error.Code.ShouldBe("SESSION_NOT_CLOSING");
        session.EnsureOpen().IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Cancelling_the_closing_reopens_the_session_and_forgets_the_declaration()
    {
        var session = Closing();

        session.CancelClosing().IsSuccess.ShouldBeTrue();

        session.Status.ShouldBe(SessionStatus.Open);
        session.IsDeclared.ShouldBeFalse();
        session.CountedCash.ShouldBeNull();
        session.FloatLeft.ShouldBeNull();
        Open().CancelClosing().Error.Code.ShouldBe("SESSION_NOT_CLOSING");
    }
}

public sealed class CashMovementTests
{
    private static readonly CashMovementReason Vault = CashMovementReason.Define("VAULT_DROP", "Retiro a bóveda", ReasonDirection.Out, false, 1);
    private static readonly CashMovementReason FloatIn = CashMovementReason.Define("FLOAT_IN", "Ingreso de base", ReasonDirection.In, false, 4);
    private static readonly CashMovementReason Other = CashMovementReason.Define("OTHER", "Otro", ReasonDirection.Both, true, 5);

    private static Result<CashMovement> Create(MovementType type, decimal amount, CashMovementReason reason, string? note = null, Guid? reverses = null, string? refType = null, Guid? refId = null) =>
        CashMovement.Create(null, Guid.NewGuid(), 1, type, amount, reason, note, refType, refId, reverses, null);

    [Fact]
    public void A_valid_withdrawal_is_created() => Create(MovementType.Out, 200000m, Vault).IsSuccess.ShouldBeTrue();

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void The_amount_must_be_positive(int amount) => Create(MovementType.Out, amount, Vault).IsFailure.ShouldBeTrue();

    [Fact]
    public void The_reason_must_allow_the_direction()
    {
        Create(MovementType.In, 1000m, Vault).Error.Errors![0].Code.ShouldBe("reason_direction_mismatch");
        Create(MovementType.Out, 1000m, FloatIn).IsFailure.ShouldBeTrue();
        Create(MovementType.In, 1000m, FloatIn).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void The_other_reason_requires_a_note()
    {
        Create(MovementType.Out, 1000m, Other).Error.Code.ShouldBe("REASON_REQUIRED");
        Create(MovementType.Out, 1000m, Other, "Taxi").IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void A_reversal_may_go_against_the_direction_of_its_reason()
    {
        Create(MovementType.In, 200000m, Vault, reverses: Guid.NewGuid()).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void The_reference_type_and_id_go_together()
    {
        Create(MovementType.Out, 1000m, Vault, refType: "PURCHASE_ORDER").IsFailure.ShouldBeTrue();
        Create(MovementType.Out, 1000m, Vault, refType: "PURCHASE_ORDER", refId: Guid.NewGuid()).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void The_inverse_type_flips_the_direction()
    {
        Create(MovementType.Out, 10m, Vault).Value.InverseType.ShouldBe(MovementType.In);
        Create(MovementType.In, 10m, FloatIn).Value.InverseType.ShouldBe(MovementType.Out);
    }
}

public sealed class PaymentMethodAndSettingsTests
{
    [Fact]
    public void A_method_needs_a_lowercase_code_and_a_name()
    {
        PaymentMethod.Create(null, "Bad Code", "X", PaymentKind.Other, false, false, null, 1, null).IsFailure.ShouldBeTrue();
        PaymentMethod.Create(null, "wallet", " ", PaymentKind.Other, false, false, null, 1, null).IsFailure.ShouldBeTrue();
        PaymentMethod.Create(null, "WALLET", "Billetera", PaymentKind.Other, true, false, null, 1, null).Value.Code.ShouldBe("wallet");
    }

    [Fact]
    public void Patching_reports_only_what_changed()
    {
        var method = PaymentMethod.Create(null, "card", "Tarjeta", PaymentKind.Card, true, false, null, 2, null).Value;

        var changed = method.Update(new PaymentMethodPatch(Name: "Tarjeta datáfono", RequiresReference: true, Status: PaymentMethodStatus.Inactive));

        changed.Value.ShouldBe(["name", "status"]);
        method.IsActive.ShouldBeFalse();
        method.Update(new PaymentMethodPatch()).Value.ShouldBeEmpty();
    }

    [Fact]
    public void Branch_scope_can_be_set_and_cleared_but_not_emptied()
    {
        var method = PaymentMethod.Create(null, "card", "Tarjeta", PaymentKind.Card, true, false, null, 2, null).Value;
        var branch = Guid.NewGuid();

        method.Update(new PaymentMethodPatch(BranchIds: Patchable<IReadOnlyList<Guid>?>.Of([branch]))).Value.ShouldBe(["branch_ids"]);
        method.BranchIds.ShouldBe([branch]);
        method.Update(new PaymentMethodPatch(BranchIds: Patchable<IReadOnlyList<Guid>?>.Of([]))).IsFailure.ShouldBeTrue();
        method.Update(new PaymentMethodPatch(BranchIds: Patchable<IReadOnlyList<Guid>?>.Of(null))).Value.ShouldBe(["branch_ids"]);
        method.BranchIds.ShouldBeNull();
    }

    [Fact]
    public void Register_settings_have_the_documented_defaults()
    {
        var settings = RegisterCashSettings.DefaultsFor(Guid.NewGuid());

        settings.AllowSharedSession.ShouldBeFalse();
        settings.BlindClose.ShouldBeTrue();
        settings.ClosingTolerance.ShouldBe(2000m);
        settings.WithdrawalApprovalThreshold.ShouldBe(500000m);
    }

    [Theory]
    [InlineData(500000, false)]
    [InlineData(500001, true)]
    [InlineData(200000, false)]
    public void Withdrawals_strictly_above_the_threshold_need_approval(int amount, bool needs) =>
        RegisterCashSettings.DefaultsFor(Guid.NewGuid()).WithdrawalNeedsApproval(amount).ShouldBe(needs);

    [Fact]
    public void A_null_threshold_disables_the_approval_and_negative_values_are_rejected()
    {
        var settings = RegisterCashSettings.Create(Guid.NewGuid(), false, true, 0m, 2000m, null).Value;

        settings.WithdrawalNeedsApproval(99999999m).ShouldBeFalse();
        RegisterCashSettings.Create(Guid.NewGuid(), false, true, 0m, -1m, null).IsFailure.ShouldBeTrue();
        RegisterCashSettings.Create(Guid.NewGuid(), false, true, -1m, 2000m, null).IsFailure.ShouldBeTrue();
    }
}
