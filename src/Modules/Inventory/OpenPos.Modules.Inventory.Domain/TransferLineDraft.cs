// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>Draft of a transfer line, before the transfer exists.</summary>
/// <param name="VariantId">Variant that travels.</param>
/// <param name="Quantity">Quantity sent.</param>
public sealed record TransferLineDraft(Guid VariantId, decimal Quantity);
