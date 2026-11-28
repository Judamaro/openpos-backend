// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Tests;

public sealed class CashMovementTests
{
    private static readonly CashMovementReason Vault = CashMovementReason.Define("VAULT_DROP", "Retiro a bóveda", ReasonDirection.Out, false, 1);
    private static readonly CashMovementReason FloatIn = CashMovementReason.Define("FLOAT_IN", "Ingreso de base", ReasonDirection.In, false, 4);
    private static readonly CashMovementReason Other = CashMovementReason.Define("OTHER", "Otro", ReasonDirection.Both, true, 5);

    private static Result<CashMovement> Create(MovementType type, decimal amount, CashMovementReason reason, string? note = null, Guid? reverses = null, string? refType = null, Guid? refId = null) =>
        CashMovement.Create(null, Guid.NewGuid(), 1, type, amount, reason, note, refType, refId, reverses, null);

    [Fact]
    public void A_valid_withdrawal_is_created() => Assert.True(Create(MovementType.Out, 200000m, Vault).IsSuccess);

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void The_amount_must_be_positive(int amount) => Assert.True(Create(MovementType.Out, amount, Vault).IsFailure);

    [Fact]
    public void The_reason_must_allow_the_direction()
    {
        Assert.Equal("reason_direction_mismatch", Create(MovementType.In, 1000m, Vault).Error.Errors![0].Code);
        Assert.True(Create(MovementType.Out, 1000m, FloatIn).IsFailure);
        Assert.True(Create(MovementType.In, 1000m, FloatIn).IsSuccess);
    }

    [Fact]
    public void The_other_reason_requires_a_note()
    {
        Assert.Equal("REASON_REQUIRED", Create(MovementType.Out, 1000m, Other).Error.Code);
        Assert.True(Create(MovementType.Out, 1000m, Other, "Taxi").IsSuccess);
    }

    [Fact]
    public void A_reversal_may_go_against_the_direction_of_its_reason()
    {
        Assert.True(Create(MovementType.In, 200000m, Vault, reverses: Guid.NewGuid()).IsSuccess);
    }

    [Fact]
    public void The_reference_type_and_id_go_together()
    {
        Assert.True(Create(MovementType.Out, 1000m, Vault, refType: "PURCHASE_ORDER").IsFailure);
        Assert.True(Create(MovementType.Out, 1000m, Vault, refType: "PURCHASE_ORDER", refId: Guid.NewGuid()).IsSuccess);
    }

    [Fact]
    public void The_inverse_type_flips_the_direction()
    {
        Assert.Equal(MovementType.In, Create(MovementType.Out, 10m, Vault).Value.InverseType);
        Assert.Equal(MovementType.Out, Create(MovementType.In, 10m, FloatIn).Value.InverseType);
    }
}
