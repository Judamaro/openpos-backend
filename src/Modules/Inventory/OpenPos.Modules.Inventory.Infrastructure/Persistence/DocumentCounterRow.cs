// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Persistence;

/// <summary>Counter behind the numbers of a kind of stock document (<c>COUNT</c> per branch, <c>TRANSFER</c> global).</summary>
internal sealed class DocumentCounterRow
{
    /// <summary>Gets or sets the kind of document.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Gets or sets the scope of the counter: the branch for counts, <see cref="Guid.Empty"/> for transfers.</summary>
    public Guid ScopeId { get; set; }

    /// <summary>Gets or sets the last number handed out.</summary>
    public long LastNumber { get; set; }
}
