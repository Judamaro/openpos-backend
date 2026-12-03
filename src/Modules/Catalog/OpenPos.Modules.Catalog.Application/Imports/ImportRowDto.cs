// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Imports;

/// <summary>The outcome of validating one row of an import file (CAT-03 RN-3).</summary>
/// <param name="Row">The row number in the file, header included.</param>
/// <param name="Status">VALID, ERROR or WARNING.</param>
/// <param name="Action">CREATE, UPDATE, UNCHANGED or INVALID.</param>
/// <param name="Sku">The SKU of the row, or null when the cell was empty.</param>
/// <param name="Values">The values read from the file (money as strings).</param>
/// <param name="Issues">The errors and warnings of the row.</param>
public sealed record ImportRowDto(int Row, string Status, string Action, string? Sku, JsonElement Values, IReadOnlyList<ImportRowIssueDto> Issues);
