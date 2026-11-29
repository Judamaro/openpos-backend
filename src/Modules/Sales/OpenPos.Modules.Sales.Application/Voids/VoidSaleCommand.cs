// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Voids;

/// <summary>
/// POST /sales/{id}/void (POS-06): reverses a COMPLETED sale as a whole: status, stock, payments and cash, in one transaction. Needs
/// <c>sales.void</c> (or an override) within the <c>max_void_amount</c> of the authorizer, and <c>sales.void.closed_session</c> for a sale of a
/// closed cash session.
/// </summary>
/// <param name="SaleId">The sale.</param>
/// <param name="ReasonCode">The reason from the catalog.</param>
/// <param name="Note">A free note.</param>
/// <param name="IdempotencyKey">The idempotency key.</param>
[Audited(PermissionCodes.SalesVoid)]
[Audited(PermissionCodes.SalesVoidClosedSession)]
public sealed record VoidSaleCommand(Guid SaleId, string? ReasonCode, string? Note, string? IdempotencyKey) : ICommand<SaleDto>, IIdempotentCommand;
