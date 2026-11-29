// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Audit;

/// <summary>GET /audit/archives/{id}/download: the compressed, signed archive of one month.</summary>
/// <param name="ArchiveId">The archive.</param>
[Audited(PermissionCodes.AuditExport)]
public sealed record DownloadAuditArchiveQuery(Guid ArchiveId) : IQuery<AuditArchiveFile>;
