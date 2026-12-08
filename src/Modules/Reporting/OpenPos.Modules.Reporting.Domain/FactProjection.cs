// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Domain;

/// <summary>
/// One row of <c>fact_projections</c>: the facts of a sale (or of its void) are already in the daily tables. The event consumers claim their record before they write and
/// skip the sale when it exists, and a repair of a range writes the records of everything it rebuilt, so a sale counted by a repair is not counted again when its event is
/// consumed later.
/// </summary>
/// <param name="SaleId">The sale.</param>
/// <param name="Kind">What was projected.</param>
public sealed record FactProjection(Guid SaleId, FactProjectionKind Kind);
