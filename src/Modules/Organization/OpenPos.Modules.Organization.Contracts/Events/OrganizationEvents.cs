// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Contracts.Events;

/// <summary><c>settings.business_updated</c>: the changed fields with their previous and new values (spec CFG-01).</summary>
/// <param name="SettingsId">Identifier of the settings record.</param>
/// <param name="Changes">The changed fields.</param>
[IntegrationEventType("settings.business_updated")]
public sealed record BusinessSettingsUpdated(Guid SettingsId, IReadOnlyList<FieldChange> Changes) : IIntegrationEvent;

/// <summary>A terminal was paired to a register (CFG-04).</summary>
/// <param name="TerminalId">Identifier of the terminal.</param>
/// <param name="RegisterId">Register it was paired to.</param>
/// <param name="BranchId">Branch of the register.</param>
/// <param name="Name">Display name of the device.</param>
/// <param name="Platform">Platform of the device.</param>
[IntegrationEventType("terminal.paired")]
public sealed record TerminalPaired(Guid TerminalId, Guid RegisterId, Guid BranchId, string Name, string Platform) : IIntegrationEvent;

/// <summary>A terminal was revoked together with its sessions (CFG-04).</summary>
/// <param name="TerminalId">Identifier of the terminal.</param>
/// <param name="RegisterId">Register it was paired to.</param>
/// <param name="BranchId">Branch of the register.</param>
/// <param name="Name">Display name of the device.</param>
/// <param name="SessionsRevoked">Number of auth sessions revoked.</param>
[IntegrationEventType("terminal.revoked")]
public sealed record TerminalRevoked(Guid TerminalId, Guid RegisterId, Guid BranchId, string Name, int SessionsRevoked) : IIntegrationEvent;
