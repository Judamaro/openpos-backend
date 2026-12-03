// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>What the destination reports for one line of a transfer.</summary>
/// <param name="LineId">The transfer line.</param>
/// <param name="QuantityReceived">Quantity that arrived.</param>
public sealed record TransferReceiptDraft(Guid LineId, decimal QuantityReceived);
