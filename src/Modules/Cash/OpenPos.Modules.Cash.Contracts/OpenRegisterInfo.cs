// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Contracts;

/// <summary>A register with an OPEN or CLOSING cash session (dashboard, REP-03 RN-1).</summary>
/// <param name="RegisterId">The register.</param>
/// <param name="BranchId">The branch.</param>
/// <param name="SessionId">The session.</param>
/// <param name="OpenedBy">The cashier that opened it.</param>
/// <param name="OpenedAt">When it was opened.</param>
/// <param name="Status">The state: <c>OPEN</c> or <c>CLOSING</c>.</param>
public sealed record OpenRegisterInfo(Guid RegisterId, Guid BranchId, Guid SessionId, Guid OpenedBy, DateTimeOffset OpenedAt, string Status);
