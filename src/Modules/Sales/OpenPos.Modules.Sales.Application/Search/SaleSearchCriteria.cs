// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Search;

/// <summary>The filters of the sales search; all optional and combined with AND.</summary>
/// <param name="TicketNumber">Exact ticket number (case-insensitive).</param>
/// <param name="From">Completed at or after.</param>
/// <param name="To">Completed before.</param>
/// <param name="Total">Exact total.</param>
/// <param name="CustomerId">The customer.</param>
/// <param name="ReferenceLast4">The last 4 characters of the reference of any payment.</param>
/// <param name="Status">The status (COMPLETED, VOIDED...).</param>
/// <param name="BranchId">The branch scope.</param>
/// <param name="CashierId">Restricts the search to the sales of one cashier.</param>
/// <param name="Limit">The page size (up to 200).</param>
/// <param name="Cursor">The opaque cursor of the next page.</param>
/// <param name="Sort">The sort (<c>completed_at</c>, <c>total</c>, <c>ticket_number</c>; <c>-</c> for descending), or null for newest first. For PARKED: <c>parked_at</c> or <c>total</c>, default newest parked first.</param>
/// <param name="RegisterId">Restricts the search to the sales of one register (used to list the parked sales of a register, POS-02 RN-6).</param>
/// <param name="Owner">Limits the search to the sales of one user (set for a caller without broad visibility), or null.</param>
public sealed record SaleSearchCriteria(
    string? TicketNumber,
    DateTimeOffset? From,
    DateTimeOffset? To,
    decimal? Total,
    Guid? CustomerId,
    string? ReferenceLast4,
    SaleStatus? Status,
    Guid? BranchId,
    Guid? CashierId,
    int? Limit,
    string? Cursor,
    string? Sort = null,
    Guid? RegisterId = null,
    SaleOwnerScope? Owner = null);

/// <summary>
/// The sales a user owns (ADR 0017 §15): the ones he rang up online (<c>cashier_id</c>) and the ones a terminal pushed into a cash session he opened
/// (a pushed sale carries the operator the terminal claims, which proves nothing).
/// </summary>
/// <param name="UserId">The user.</param>
/// <param name="SessionIds">The cash sessions the user opened (within the searched period).</param>
public sealed record SaleOwnerScope(Guid UserId, IReadOnlyCollection<Guid> SessionIds);
