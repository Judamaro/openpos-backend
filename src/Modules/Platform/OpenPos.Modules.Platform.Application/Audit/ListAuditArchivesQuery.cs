// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Audit;

/// <summary>GET /audit/archives: the months of the audit trail archived after the retention window.</summary>
public sealed record ListAuditArchivesQuery : IQuery<IReadOnlyList<AuditArchiveDto>>;
