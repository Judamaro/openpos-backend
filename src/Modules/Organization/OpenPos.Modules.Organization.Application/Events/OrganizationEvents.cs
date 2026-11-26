// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Events;
using OpenPos.Modules.Organization.Domain;

namespace OpenPos.Modules.Organization.Application.Events;

/// <summary><c>settings.business_updated</c>: the changed fields with their previous and new values (spec CFG-01).</summary>
[IntegrationEventType("settings.business_updated")]
public sealed record BusinessSettingsUpdated(Guid SettingsId, IReadOnlyList<FieldChange> Changes) : IIntegrationEvent;

[IntegrationEventType("terminal.paired")]
public sealed record TerminalPaired(Guid TerminalId, Guid RegisterId, Guid BranchId, string Name, string Platform) : IIntegrationEvent;

[IntegrationEventType("terminal.revoked")]
public sealed record TerminalRevoked(Guid TerminalId, Guid RegisterId, Guid BranchId, string Name, int SessionsRevoked) : IIntegrationEvent;
