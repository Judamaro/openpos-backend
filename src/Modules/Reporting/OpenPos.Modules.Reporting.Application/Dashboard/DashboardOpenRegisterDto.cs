// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Dashboard;

/// <summary>A register with an open cash session.</summary>
/// <param name="RegisterId">The register.</param>
/// <param name="RegisterName">The register name.</param>
/// <param name="BranchId">The branch.</param>
/// <param name="CashierId">The cashier that opened the session.</param>
/// <param name="CashierName">The cashier name.</param>
/// <param name="OpenedAt">When it was opened.</param>
/// <param name="Status"><c>OPEN</c> or <c>CLOSING</c>.</param>
public sealed record DashboardOpenRegisterDto(Guid RegisterId, string? RegisterName, Guid BranchId, Guid CashierId, string? CashierName, DateTimeOffset OpenedAt, string Status);
