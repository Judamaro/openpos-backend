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

/// <summary>A branch was created (CFG-04).</summary>
/// <param name="BranchId">Identifier of the branch.</param>
/// <param name="Code">Unique code of the branch.</param>
/// <param name="Name">Display name.</param>
/// <param name="Timezone">IANA zone; null inherits the business time zone.</param>
/// <param name="FiscalEstablishmentCode">Fiscal establishment code, if any.</param>
[IntegrationEventType("branch.created")]
public sealed record BranchCreated(Guid BranchId, string Code, string Name, string? Timezone, string? FiscalEstablishmentCode) : IIntegrationEvent;

/// <summary>A branch changed: the edited fields, or <c>is_main</c> when the main branch moved (CFG-04).</summary>
/// <param name="BranchId">Identifier of the branch.</param>
/// <param name="Code">Code of the branch.</param>
/// <param name="Changes">The changed fields with their previous and new values.</param>
[IntegrationEventType("branch.updated")]
public sealed record BranchUpdated(Guid BranchId, string Code, IReadOnlyList<FieldChange> Changes) : IIntegrationEvent;

/// <summary>A branch was deactivated (CFG-04).</summary>
/// <param name="BranchId">Identifier of the branch.</param>
/// <param name="Code">Code of the branch.</param>
[IntegrationEventType("branch.deactivated")]
public sealed record BranchDeactivated(Guid BranchId, string Code) : IIntegrationEvent;

/// <summary>A branch was reactivated (CFG-04).</summary>
/// <param name="BranchId">Identifier of the branch.</param>
/// <param name="Code">Code of the branch.</param>
[IntegrationEventType("branch.activated")]
public sealed record BranchActivated(Guid BranchId, string Code) : IIntegrationEvent;

/// <summary>A register was created (CFG-04).</summary>
/// <param name="RegisterId">Identifier of the register.</param>
/// <param name="BranchId">Branch of the register.</param>
/// <param name="Code">Code of the register.</param>
/// <param name="Name">Display name.</param>
/// <param name="TicketPrefix">Prefix of its ticket numbers.</param>
/// <param name="NextTicketNumber">Number the first sale receives.</param>
[IntegrationEventType("register.created")]
public sealed record RegisterCreated(Guid RegisterId, Guid BranchId, string Code, string Name, string TicketPrefix, long NextTicketNumber) : IIntegrationEvent;

/// <summary>A register changed (CFG-04).</summary>
/// <param name="RegisterId">Identifier of the register.</param>
/// <param name="BranchId">Branch of the register.</param>
/// <param name="Code">Code of the register.</param>
/// <param name="Changes">The changed fields with their previous and new values.</param>
[IntegrationEventType("register.updated")]
public sealed record RegisterUpdated(Guid RegisterId, Guid BranchId, string Code, IReadOnlyList<FieldChange> Changes) : IIntegrationEvent;

/// <summary>A register was deactivated together with its terminals (CFG-04).</summary>
/// <param name="RegisterId">Identifier of the register.</param>
/// <param name="BranchId">Branch of the register.</param>
/// <param name="Code">Code of the register.</param>
/// <param name="TerminalsRevoked">Number of terminals revoked with it.</param>
[IntegrationEventType("register.deactivated")]
public sealed record RegisterDeactivated(Guid RegisterId, Guid BranchId, string Code, int TerminalsRevoked) : IIntegrationEvent;

/// <summary>A register was reactivated (CFG-04).</summary>
/// <param name="RegisterId">Identifier of the register.</param>
/// <param name="BranchId">Branch of the register.</param>
/// <param name="Code">Code of the register.</param>
[IntegrationEventType("register.activated")]
public sealed record RegisterActivated(Guid RegisterId, Guid BranchId, string Code) : IIntegrationEvent;
