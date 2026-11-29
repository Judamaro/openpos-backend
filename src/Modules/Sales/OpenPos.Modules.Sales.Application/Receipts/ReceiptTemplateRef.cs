// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Receipts;

/// <summary>The print template that goes with a receipt (TIC-01: the server hands the client the document and a template).</summary>
/// <param name="Id">The template.</param>
/// <param name="Name">The name.</param>
/// <param name="PaperWidth">The paper width in millimetres.</param>
/// <param name="Body">The Mustache body.</param>
public sealed record ReceiptTemplateRef(Guid Id, string Name, int PaperWidth, string Body);
