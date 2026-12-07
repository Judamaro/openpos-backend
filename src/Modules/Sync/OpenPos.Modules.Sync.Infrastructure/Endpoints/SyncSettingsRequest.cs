// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Endpoints;

/// <summary>Body of PATCH /settings/sync.</summary>
/// <param name="TicketBlockSize">How many consecutive ticket numbers a terminal reserves at once (10 to 10,000).</param>
public sealed record SyncSettingsRequest(int? TicketBlockSize);
