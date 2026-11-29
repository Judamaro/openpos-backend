// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Facts;

/// <summary>Outcome of a rebuild or verification of the facts over a range.</summary>
/// <param name="From">First day.</param>
/// <param name="To">Last day.</param>
/// <param name="SalesChecked">Sales read from Sales.</param>
/// <param name="RowsChecked">Fact rows compared (union of stored and recomputed keys).</param>
/// <param name="Mismatches">Rows that were missing, extra or different.</param>
/// <param name="Repaired">Whether the stored rows were replaced.</param>
public sealed record FactsVerification(DateOnly From, DateOnly To, int SalesChecked, int RowsChecked, int Mismatches, bool Repaired);
