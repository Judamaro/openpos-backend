// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>What a terminal reports about itself in a heartbeat besides being alive (OFF-01 RN-2).</summary>
/// <param name="ClientTime">The clock of the device; the server stores the skew against its own.</param>
/// <param name="PendingOperations">How many operations wait in the offline queue.</param>
/// <param name="OldestPendingAt">When the oldest queued operation was created.</param>
public sealed record HeartbeatReport(DateTimeOffset? ClientTime, int? PendingOperations, DateTimeOffset? OldestPendingAt);
