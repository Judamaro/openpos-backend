// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Endpoints;

/// <summary>Body of POST /terminals/pair.</summary>
/// <param name="Code">The pairing code.</param>
/// <param name="Name">Display name of the device.</param>
/// <param name="Platform">Platform of the device.</param>
public sealed record PairTerminalRequest(string Code, string Name, string? Platform);

/// <summary>Optional body of POST /terminals/current/heartbeat.</summary>
/// <param name="AppVersion">App version of the device.</param>
/// <param name="ClientTime">The clock of the device; the server stores the skew against its own (OFF-01 RN-2).</param>
/// <param name="PendingOperations">How many operations wait in the offline queue (zero or greater).</param>
/// <param name="OldestPendingAt">When the oldest queued operation was created.</param>
public sealed record HeartbeatRequest(string? AppVersion, DateTimeOffset? ClientTime, int? PendingOperations, DateTimeOffset? OldestPendingAt);

/// <summary>Body of PATCH /terminals/{id}.</summary>
/// <param name="Name">The new display name, 1 to 60 characters.</param>
public sealed record RenameTerminalRequest(string? Name);
