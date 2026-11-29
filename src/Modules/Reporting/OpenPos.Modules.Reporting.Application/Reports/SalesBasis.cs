// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Reports;

/// <summary>Day on which a later void is subtracted (REP-01 RN-4).</summary>
public enum SalesBasis
{
    /// <summary>On the day of the sale (the default).</summary>
    SaleDate,

    /// <summary>On the day of the void.</summary>
    AccountingDate,
}
