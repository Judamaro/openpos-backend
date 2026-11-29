// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain;

/// <summary>
/// The tax profile that applied to a line when it was priced (CFG-05 RN-5): kept on the line so the sale can be recalculated and printed
/// exactly as it was, whatever the catalog says later. <see cref="Source"/> is where it came from (PRODUCT, CATEGORY, PARENT_CATEGORY, DEFAULT).
/// </summary>
/// <param name="ProfileId">The profile identifier.</param>
/// <param name="ProfileName">The profile name.</param>
/// <param name="Source">The source.</param>
/// <param name="Rules">The rules.</param>
public sealed record TaxProfileSnapshot(Guid? ProfileId, string? ProfileName, string? Source, IReadOnlyList<TaxRuleInput> Rules)
{
    /// <summary>No profile applies: the line carries no tax.</summary>
    public static TaxProfileSnapshot None { get; } = new(null, null, null, []);
}
