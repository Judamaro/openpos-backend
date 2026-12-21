// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Contracts;

/// <summary>A cash session as Sales needs it to decide where a sale goes.</summary>
/// <param name="Id">The session id.</param>
/// <param name="RegisterId">The register.</param>
/// <param name="BranchId">The branch of the register.</param>
/// <param name="Number">The sequential number of the session in the register.</param>
/// <param name="OpenedBy">The user that opened the session.</param>
/// <param name="Status">The state of the session.</param>
/// <param name="AllowShared">Whether other cashiers may sell in the session.</param>
/// <param name="OpenedAt">When the session was opened.</param>
/// <param name="HolderId">The cashier the session belongs to now (who sells in it), or <c>null</c> while it is released.</param>
public sealed record CashSessionInfo(
    Guid Id,
    Guid RegisterId,
    Guid BranchId,
    long Number,
    Guid OpenedBy,
    CashSessionState Status,
    bool AllowShared,
    DateTimeOffset OpenedAt,
    Guid? HolderId);
