// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Cash.Domain;

/// <summary>Defaults of the per-register cash settings.</summary>
public static class CashSettingsDefaults
{
    public const bool AllowSharedSession = false;
    public const bool BlindClose = true;

    /// <summary>A float that differs from the suggested one by more than this needs a note (0: any difference).</summary>
    public const decimal OpeningDifferenceThreshold = 0m;

    /// <summary>Tolerance of the closing difference (CAJ-02 RN-4: for instance 2,000 COP).</summary>
    public const decimal ClosingTolerance = 2000m;

    /// <summary>Withdrawals above this amount need <c>cash.movement.approve</c> or an override (CAJ-04 RN-3).</summary>
    public const decimal WithdrawalApprovalThreshold = 500000m;
}

/// <summary>Per-register cash settings (CAJ-01 RN-4, CAJ-02 RN-1/4, CAJ-04 RN-3). A register without a row uses the defaults.</summary>
public sealed class RegisterCashSettings : AggregateRoot<Guid>
{
    private RegisterCashSettings()
    {
    }

    /// <summary>The register these settings belong to (also the primary key).</summary>
    public Guid RegisterId => Id;

    public bool AllowSharedSession { get; private set; } = CashSettingsDefaults.AllowSharedSession;

    public bool BlindClose { get; private set; } = CashSettingsDefaults.BlindClose;

    public decimal OpeningDifferenceThreshold { get; private set; } = CashSettingsDefaults.OpeningDifferenceThreshold;

    public decimal ClosingTolerance { get; private set; } = CashSettingsDefaults.ClosingTolerance;

    /// <summary>Null disables the approval requirement for withdrawals.</summary>
    public decimal? WithdrawalApprovalThreshold { get; private set; } = CashSettingsDefaults.WithdrawalApprovalThreshold;

    /// <summary>The defaults for a register that has no stored row (not tracked, version 0).</summary>
    public static RegisterCashSettings DefaultsFor(Guid registerId) => new() { Id = registerId };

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

    public Result Apply(
        bool allowSharedSession,
        bool blindClose,
        decimal openingDifferenceThreshold,
        decimal closingTolerance,
        decimal? withdrawalApprovalThreshold)
    {
        if (openingDifferenceThreshold < 0)
        {
            return Error.Validation("opening_difference_threshold", "must not be negative");
        }

        if (closingTolerance < 0)
        {
            return Error.Validation("closing_tolerance", "must not be negative");
        }

        if (withdrawalApprovalThreshold is < 0)
        {
            return Error.Validation("withdrawal_approval_threshold", "must not be negative");
        }

        AllowSharedSession = allowSharedSession;
        BlindClose = blindClose;
        OpeningDifferenceThreshold = openingDifferenceThreshold;
        ClosingTolerance = closingTolerance;
        WithdrawalApprovalThreshold = withdrawalApprovalThreshold;
        return Result.Success();
    }

    /// <summary>True when a withdrawal of <paramref name="amount"/> needs <c>cash.movement.approve</c> (strictly above the threshold).</summary>
    public bool WithdrawalNeedsApproval(decimal amount) => WithdrawalApprovalThreshold is { } threshold && amount > threshold;
}
