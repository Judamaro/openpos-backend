// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Auditing;

/// <summary>The fields that participate in the hash of an audit row. Timestamps are microsecond-truncated UTC (PostgreSQL precision).</summary>
/// <param name="Id">Audit row identifier.</param>
/// <param name="CreatedAtUtc">UTC creation time, truncated to microseconds.</param>
/// <param name="ActorId">User that performed the action.</param>
/// <param name="AuthorizedBy">Supervisor that authorized the action through an override.</param>
/// <param name="TerminalId">Terminal from which the action was performed.</param>
/// <param name="BranchId">Branch in which the action was performed.</param>
/// <param name="Ip">Client IP address, PAN-redacted.</param>
/// <param name="UserAgent">Client user agent, PAN-redacted.</param>
/// <param name="Action">Action code, for example <c>sale.completed</c>.</param>
/// <param name="EntityType">Type of the affected entity.</param>
/// <param name="EntityId">Identifier of the affected entity.</param>
/// <param name="Before">Canonical JSON of the state before the action.</param>
/// <param name="After">Canonical JSON of the state after the action.</param>
/// <param name="RequestId">Correlation identifier of the originating request.</param>
internal sealed record AuditHashInput(
    Guid Id,
    DateTime CreatedAtUtc,
    Guid? ActorId,
    Guid? AuthorizedBy,
    Guid? TerminalId,
    Guid? BranchId,
    string? Ip,
    string? UserAgent,
    string Action,
    string? EntityType,
    string? EntityId,
    string? Before,
    string? After,
    string? RequestId);
