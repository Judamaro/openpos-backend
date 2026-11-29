// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Ledger;

/// <summary>A set of stock changes to apply to one branch in one transaction.</summary>
/// <param name="BranchId">Branch whose stock changes.</param>
/// <param name="OfflineOrigin">Whether the changes come from an offline sale (negative stock is always accepted).</param>
/// <param name="Intents">The requested changes.</param>
public sealed record PostingRequest(Guid BranchId, bool OfflineOrigin, IReadOnlyList<MovementIntent> Intents);
