// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain;

/// <summary>The quantity of one line of the original sale that goes to a part of a split.</summary>
/// <param name="LineId">The line of the original sale.</param>
/// <param name="Quantity">The quantity assigned to the part.</param>
public sealed record SplitLineQuantity(Guid LineId, decimal Quantity);

/// <summary>One part of a split: the portions of lines that become a child sale.</summary>
/// <param name="Lines">The portions.</param>
public sealed record SplitPart(IReadOnlyList<SplitLineQuantity> Lines);

/// <summary>A line whose parts do not add up to its quantity.</summary>
/// <param name="LineId">The line.</param>
/// <param name="Quantity">The quantity of the line.</param>
/// <param name="Assigned">What the parts assign to it.</param>
public sealed record SplitShortfall(Guid LineId, decimal Quantity, decimal Assigned);
