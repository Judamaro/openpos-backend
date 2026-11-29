// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Receipts;

/// <summary>What a receipt request produces: the neutral document (JSON), or the rendered bytes (ESC/POS) or text.</summary>
/// <param name="Document">The document, for the JSON format.</param>
/// <param name="Content">The rendered content, for ESC/POS and text.</param>
/// <param name="ContentType">The media type of <paramref name="Content"/>.</param>
public sealed record ReceiptOutput(ReceiptDocument? Document, byte[]? Content, string? ContentType);
