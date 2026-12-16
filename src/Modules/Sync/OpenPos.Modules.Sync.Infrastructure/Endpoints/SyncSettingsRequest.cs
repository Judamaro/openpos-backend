// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Endpoints;

/// <summary>Body of PATCH /settings/sync.</summary>
/// <param name="TicketBlockSize">How many consecutive ticket numbers a terminal reserves at once (10 to 10,000).</param>
/// <param name="ConflictPiiRetentionDays">Days a resolved duplicate-customer conflict keeps the personal data it copied (7 to 3,650).</param>
public sealed record SyncSettingsRequest(int? TicketBlockSize, int? ConflictPiiRetentionDays);

/// <summary>Body of POST /sync/conflicts/{id}/resolve (OFF-03 RN-4).</summary>
/// <param name="Resolution">KEEP_CLIENT, KEEP_SERVER, MERGE or DISCARD.</param>
/// <param name="MergeTargetId">For MERGE, the customer that stays (the existing one by default).</param>
/// <param name="Note">Why (required, 500 characters at most).</param>
public sealed record ResolveSyncConflictRequest(string? Resolution, Guid? MergeTargetId, string? Note);
