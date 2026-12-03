// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Persistence;

/// <summary>A row of the <c>void_reasons</c> catalog (POS-06).</summary>
internal sealed class VoidReasonRow : AuditedRow
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Status { get; set; } = "ACTIVE";

    public int SortOrder { get; set; }
}
