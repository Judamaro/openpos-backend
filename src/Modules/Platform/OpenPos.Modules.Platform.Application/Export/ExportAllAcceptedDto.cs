// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Export;

/// <summary>The answer to <c>POST /system/export-all</c>: the job that will build the file.</summary>
/// <param name="JobId">The export job.</param>
/// <param name="Status">Always <c>PENDING</c>.</param>
/// <param name="StatusUrl">Where to poll the job; the file is at <c>{status_url}/download</c> once completed.</param>
public sealed record ExportAllAcceptedDto(Guid JobId, string Status, string StatusUrl);
