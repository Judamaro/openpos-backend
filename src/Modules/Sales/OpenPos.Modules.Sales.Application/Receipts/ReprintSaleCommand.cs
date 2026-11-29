// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Receipts;

/// <summary>
/// POST /sales/{id}/reprint (TIC-03): the receipt as a copy (<c>is_copy</c>, <c>reprint_number</c>, date, plus ANULADA when voided). The cashier
/// reprints the last sale of the open session freely; anything else needs <c>sales.receipt.reprint</c>. Counted and audited.
/// </summary>
/// <param name="SaleId">The sale.</param>
/// <param name="Format">json (default), escpos or text.</param>
/// <param name="PrinterId">The printer whose width and codepage are used.</param>
public sealed record ReprintSaleCommand(Guid SaleId, string? Format, Guid? PrinterId) : ICommand<ReceiptOutput>;
