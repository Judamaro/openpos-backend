// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Receipts;

/// <summary>POST /sales/{id}/print-status (TIC-01 RN-5): the client reports PRINTED or FAILED; the sale itself never changes.</summary>
/// <param name="SaleId">The sale.</param>
/// <param name="Status">PRINTED or FAILED.</param>
/// <param name="Error">What went wrong, for FAILED.</param>
/// <param name="PrinterId">The printer used.</param>
public sealed record ReportPrintStatusCommand(Guid SaleId, string? Status, string? Error, Guid? PrinterId) : ICommand<PrintStatusDto>;
