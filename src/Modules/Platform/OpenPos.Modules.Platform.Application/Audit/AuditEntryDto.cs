// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Audit;

/// <summary>An entry of the audit trail as returned by <c>GET /audit</c> (SEG-01 RN-2). <c>before</c> and <c>after</c> are the masked JSON diffs.</summary>
/// <param name="Id">The entry id.</param>
/// <param name="Seq">Position in the hash chain.</param>
/// <param name="CreatedAt">Server timestamp.</param>
/// <param name="ActorId">The actor.</param>
/// <param name="AuthorizedBy">The supervisor that authorized the action through an override.</param>
/// <param name="TerminalId">The terminal.</param>
/// <param name="BranchId">The branch.</param>
/// <param name="Ip">The client IP.</param>
/// <param name="UserAgent">The client user agent.</param>
/// <param name="Action">The action, <c>module.resource.action</c>.</param>
/// <param name="EntityType">The affected entity type.</param>
/// <param name="EntityId">The affected entity id.</param>
/// <param name="Before">The state before the change.</param>
/// <param name="After">The state after the change.</param>
/// <param name="RequestId">The request correlation id.</param>
/// <param name="PrevHash">Hash of the previous entry.</param>
/// <param name="Hash">Hash of this entry.</param>
public sealed record AuditEntryDto(
    Guid Id,
    long Seq,
    DateTimeOffset CreatedAt,
    Guid? ActorId,
    Guid? AuthorizedBy,
    Guid? TerminalId,
    Guid? BranchId,
    string? Ip,
    string? UserAgent,
    string Action,
    string? EntityType,
    string? EntityId,
    JsonNode? Before,
    JsonNode? After,
    string? RequestId,
    string PrevHash,
    string Hash);
