// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Receipts;

/// <summary>
/// GET /sales/{id}/receipt (TIC-01): the neutral receipt as JSON (with the template of the register for the paper width), or rendered with
/// <c>format=escpos</c> (bytes) or <c>format=text</c> for the printer of <c>printer_id</c>.
/// </summary>
/// <param name="SaleId">The sale.</param>
/// <param name="Format">json (default), escpos or text.</param>
/// <param name="PrinterId">The printer whose width and codepage are used.</param>
public sealed record GetReceiptQuery(Guid SaleId, string? Format, Guid? PrinterId) : IQuery<ReceiptOutput>;
