// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Tests;

public sealed class PaymentMethodAndSettingsTests
{
    [Fact]
    public void A_method_needs_a_lowercase_code_and_a_name()
    {
        Assert.True(PaymentMethod.Create(null, "Bad Code", "X", PaymentKind.Other, false, false, null, 1, null).IsFailure);
        Assert.True(PaymentMethod.Create(null, "wallet", " ", PaymentKind.Other, false, false, null, 1, null).IsFailure);
        Assert.Equal("wallet", PaymentMethod.Create(null, "WALLET", "Billetera", PaymentKind.Other, true, false, null, 1, null).Value.Code);
    }

    [Fact]
    public void Patching_reports_only_what_changed()
    {
        var method = PaymentMethod.Create(null, "card", "Tarjeta", PaymentKind.Card, true, false, null, 2, null).Value;

        var changed = method.Update(new PaymentMethodPatch(Name: "Tarjeta datáfono", RequiresReference: true, Status: PaymentMethodStatus.Inactive));

        Assert.Equal(new[] { "name", "status" }, changed.Value);
        Assert.False(method.IsActive);
        Assert.Empty(method.Update(new PaymentMethodPatch()).Value);
    }

    [Fact]
    public void Branch_scope_can_be_set_and_cleared_but_not_emptied()
    {
        var method = PaymentMethod.Create(null, "card", "Tarjeta", PaymentKind.Card, true, false, null, 2, null).Value;
        var branch = Guid.NewGuid();

        Assert.Equal(new[] { "branch_ids" }, method.Update(new PaymentMethodPatch(BranchIds: Patchable<IReadOnlyList<Guid>?>.Of([branch]))).Value);
        Assert.Equal(new[] { branch }, method.BranchIds);
        Assert.True(method.Update(new PaymentMethodPatch(BranchIds: Patchable<IReadOnlyList<Guid>?>.Of([]))).IsFailure);
        Assert.Equal(new[] { "branch_ids" }, method.Update(new PaymentMethodPatch(BranchIds: Patchable<IReadOnlyList<Guid>?>.Of(null))).Value);
        Assert.Null(method.BranchIds);
    }

    [Fact]
    public void Register_settings_have_the_documented_defaults()
    {
        var settings = RegisterCashSettings.DefaultsFor(Guid.NewGuid());

        Assert.False(settings.AllowSharedSession);
        Assert.True(settings.BlindClose);
        Assert.Equal(2000m, settings.ClosingTolerance);
        Assert.Equal(500000m, settings.WithdrawalApprovalThreshold);
    }

    [Theory]
    [InlineData(500000, false)]
    [InlineData(500001, true)]
    [InlineData(200000, false)]
    public void Withdrawals_strictly_above_the_threshold_need_approval(int amount, bool needs) =>
        Assert.Equal(needs, RegisterCashSettings.DefaultsFor(Guid.NewGuid()).WithdrawalNeedsApproval(amount));

    [Fact]
    public void A_null_threshold_disables_the_approval_and_negative_values_are_rejected()
    {
        var settings = RegisterCashSettings.Create(Guid.NewGuid(), false, true, 0m, 2000m, null).Value;

        Assert.False(settings.WithdrawalNeedsApproval(99999999m));
        Assert.True(RegisterCashSettings.Create(Guid.NewGuid(), false, true, 0m, -1m, null).IsFailure);
        Assert.True(RegisterCashSettings.Create(Guid.NewGuid(), false, true, -1m, 2000m, null).IsFailure);
    }
}
