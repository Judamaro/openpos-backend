// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Audit;

/// <summary>Walks the audit hash chain (optionally restricted to a date range) and reports the first broken link (SEG-01 RN-4).</summary>
/// <param name="From">The start of the range, or null to start at the first entry.</param>
/// <param name="To">The end of the range, or null to walk to the last entry.</param>
public sealed record VerifyAuditChainQuery(DateTimeOffset? From, DateTimeOffset? To) : IQuery<AuditChainVerification>;
