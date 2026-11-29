// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Contracts.Events;

/// <summary>A cash session was opened.</summary>
/// <param name="SessionId">The session.</param>
/// <param name="RegisterId">The register.</param>
/// <param name="BranchId">The branch of the register.</param>
/// <param name="Number">The sequential number of the session in the register.</param>
/// <param name="OpenedBy">The user that opened the session.</param>
/// <param name="OpeningFloat">The float the session opened with.</param>
/// <param name="SuggestedFloat">The float that was suggested, or <c>null</c>.</param>
[IntegrationEventType("cash_session.opened")]
public sealed record CashSessionOpened(
    Guid SessionId,
    Guid RegisterId,
    Guid BranchId,
    long Number,
    Guid OpenedBy,
    [property: MoneyString] decimal OpeningFloat,
    [property: MoneyString] decimal? SuggestedFloat) : IIntegrationEvent;
