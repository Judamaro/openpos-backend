// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Endpoints;

/// <summary>Body of POST /terminals/pair.</summary>
/// <param name="Code">The pairing code.</param>
/// <param name="Name">Display name of the device.</param>
/// <param name="Platform">Platform of the device.</param>
public sealed record PairTerminalRequest(string Code, string Name, string? Platform);

/// <summary>Optional body of POST /terminals/current/heartbeat.</summary>
/// <param name="AppVersion">App version of the device.</param>
public sealed record HeartbeatRequest(string? AppVersion);
