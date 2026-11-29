// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>Per-register cash settings (CAJ-01 RN-4, CAJ-02 RN-1/4, CAJ-04 RN-3). A register without a row uses the defaults.</summary>
public sealed class RegisterCashSettings : AggregateRoot<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private RegisterCashSettings()
    {
    }

    /// <summary>Gets the register these settings belong to (also the primary key).</summary>
    public Guid RegisterId => Id;

    /// <summary>Gets whether other cashiers may sell in the session.</summary>
    public bool AllowSharedSession { get; private set; } = CashSettingsDefaults.AllowSharedSession;

    /// <summary>Gets whether the expected amounts stay hidden from cashiers until the session is closed.</summary>
    public bool BlindClose { get; private set; } = CashSettingsDefaults.BlindClose;

    /// <summary>Gets the difference to the suggested float above which a note is needed.</summary>
    public decimal OpeningDifferenceThreshold { get; private set; } = CashSettingsDefaults.OpeningDifferenceThreshold;

    /// <summary>Gets the tolerance of the closing difference.</summary>
    public decimal ClosingTolerance { get; private set; } = CashSettingsDefaults.ClosingTolerance;

    /// <summary>Gets the withdrawal amount above which an approval is needed; <c>null</c> disables the approval requirement.</summary>
    public decimal? WithdrawalApprovalThreshold { get; private set; } = CashSettingsDefaults.WithdrawalApprovalThreshold;

    /// <summary>The defaults for a register that has no stored row (not tracked, version 0).</summary>
    /// <param name="registerId">The register.</param>
    /// <returns>The default settings.</returns>
    public static RegisterCashSettings DefaultsFor(Guid registerId) => new() { Id = registerId };

    /// <summary>Creates the settings of a register.</summary>
    /// <param name="registerId">The register.</param>
    /// <param name="allowSharedSession">Whether other cashiers may sell in the session.</param>
    /// <param name="blindClose">Whether the expected amounts stay hidden until the session is closed.</param>
    /// <param name="openingDifferenceThreshold">The difference to the suggested float above which a note is needed.</param>
    /// <param name="closingTolerance">The tolerance of the closing difference.</param>
    /// <param name="withdrawalApprovalThreshold">The withdrawal amount above which an approval is needed, or <c>null</c>.</param>
    /// <returns>The settings, or a validation error.</returns>
    public static Result<RegisterCashSettings> Create(
        Guid registerId,
        bool allowSharedSession,
        bool blindClose,
        decimal openingDifferenceThreshold,
        decimal closingTolerance,
        decimal? withdrawalApprovalThreshold)
    {
        var settings = new RegisterCashSettings { Id = registerId };
        var applied = settings.Apply(allowSharedSession, blindClose, openingDifferenceThreshold, closingTolerance, withdrawalApprovalThreshold);
        return applied.IsFailure ? applied.Error : settings;
    }

    /// <summary>Replaces every setting.</summary>
    /// <param name="allowSharedSession">Whether other cashiers may sell in the session.</param>
    /// <param name="blindClose">Whether the expected amounts stay hidden until the session is closed.</param>
    /// <param name="openingDifferenceThreshold">The difference to the suggested float above which a note is needed.</param>
    /// <param name="closingTolerance">The tolerance of the closing difference.</param>
    /// <param name="withdrawalApprovalThreshold">The withdrawal amount above which an approval is needed, or <c>null</c>.</param>
    /// <returns>Success, or a validation error.</returns>
    public Result Apply(
        bool allowSharedSession,
        bool blindClose,
        decimal openingDifferenceThreshold,
        decimal closingTolerance,
        decimal? withdrawalApprovalThreshold)
    {
        if (openingDifferenceThreshold < 0)
        {
            return RegisterCashSettingsErrors.NegativeOpeningDifferenceThreshold();
        }

        if (closingTolerance < 0)
        {
            return RegisterCashSettingsErrors.NegativeClosingTolerance();
        }

        if (withdrawalApprovalThreshold is < 0)
        {
            return RegisterCashSettingsErrors.NegativeWithdrawalApprovalThreshold();
        }

        AllowSharedSession = allowSharedSession;
        BlindClose = blindClose;
        OpeningDifferenceThreshold = openingDifferenceThreshold;
        ClosingTolerance = closingTolerance;
        WithdrawalApprovalThreshold = withdrawalApprovalThreshold;
        return Result.Success();
    }

    /// <summary>True when a withdrawal of <paramref name="amount"/> needs <c>cash.movement.approve</c> (strictly above the threshold).</summary>
    /// <param name="amount">The amount of the withdrawal.</param>
    /// <returns><c>true</c> when the amount is strictly above the threshold.</returns>
    public bool WithdrawalNeedsApproval(decimal amount) => WithdrawalApprovalThreshold is { } threshold && amount > threshold;
}
