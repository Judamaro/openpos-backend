// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Persistence;

/// <summary>Row of <c>catalog.import_job_rows</c>: the validation result of one CSV row (CAT-03 RN-3). Written in bulk with COPY, read with Dapper.</summary>
internal sealed class ImportJobRow
{
    public Guid JobId { get; set; }

    public int Row { get; set; }

    public string Status { get; set; } = string.Empty;

    public string Action { get; set; } = string.Empty;

    public string? Sku { get; set; }

    public string Values { get; set; } = "{}";

    public string Issues { get; set; } = "[]";
}
