// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>Defaults of the per-register cash settings.</summary>
public static class CashSettingsDefaults
{
    /// <summary>Whether other cashiers may sell in a session by default.</summary>
    public const bool AllowSharedSession = false;

    /// <summary>Whether the expected amounts stay hidden until the session is closed by default.</summary>
    public const bool BlindClose = true;

    /// <summary>A float that differs from the suggested one by more than this needs a note (0: any difference).</summary>
    public const decimal OpeningDifferenceThreshold = 0m;

    /// <summary>Tolerance of the closing difference (CAJ-02 RN-4: for instance 2,000 COP).</summary>
    public const decimal ClosingTolerance = 2000m;

    /// <summary>Withdrawals above this amount need <c>cash.movement.approve</c> or an override (CAJ-04 RN-3).</summary>
    public const decimal WithdrawalApprovalThreshold = 500000m;
}
