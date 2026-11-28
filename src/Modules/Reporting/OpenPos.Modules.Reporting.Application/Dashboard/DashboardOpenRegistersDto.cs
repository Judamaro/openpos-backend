// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Dashboard;

/// <summary>Registers that are open right now.</summary>
/// <param name="Count">How many.</param>
/// <param name="Items">Which.</param>
public sealed record DashboardOpenRegistersDto(int Count, IReadOnlyList<DashboardOpenRegisterDto> Items);
