// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>A row of <c>catalog.import_job_rows</c> ready to be stored.</summary>
/// <param name="Row">The row number in the file.</param>
/// <param name="Status">VALID, ERROR or WARNING.</param>
/// <param name="Action">CREATE, UPDATE, UNCHANGED or INVALID.</param>
/// <param name="Sku">The SKU, or null.</param>
/// <param name="ValuesJson">The values as a JSON object.</param>
/// <param name="IssuesJson">The issues as a JSON array.</param>
public sealed record ImportRowRecord(int Row, string Status, string Action, string? Sku, string ValuesJson, string IssuesJson);
