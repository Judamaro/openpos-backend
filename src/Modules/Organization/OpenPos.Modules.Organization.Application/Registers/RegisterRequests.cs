// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Registers;

/// <summary>POST /registers: creates an active register in an active branch (CFG-04).</summary>
/// <param name="BranchId">Branch of the register.</param>
/// <param name="Code">Code, unique within the branch (1 to 10 characters of A-Z, 0-9 and -).</param>
/// <param name="Name">Display name, 1 to 100 characters.</param>
/// <param name="TicketPrefix">Ticket prefix, unique among all registers; null derives it from the code.</param>
/// <param name="NextTicketNumber">First ticket number; null starts at 1.</param>
/// <param name="DefaultPrinterId">Default receipt printer, if any.</param>
[Audited(PermissionCodes.SettingsBranchesManage)]
public sealed record CreateRegisterCommand(Guid BranchId, string? Code, string? Name, string? TicketPrefix, long? NextTicketNumber, Guid? DefaultPrinterId) : ICommand<RegisterDto>;

/// <summary>PATCH /registers/{id}: changes a register; <c>ExpectedVersion</c> comes from <c>If-Match</c>. The branch and the code are immutable.</summary>
/// <param name="Id">The register.</param>
/// <param name="ExpectedVersion">The version the client read.</param>
/// <param name="Patch">The fields to change.</param>
[Audited(PermissionCodes.SettingsBranchesManage)]
public sealed record UpdateRegisterCommand(Guid Id, int ExpectedVersion, RegisterPatch Patch) : ICommand<RegisterDto>;

/// <summary>POST /registers/{id}/deactivate: needs no OPEN or CLOSING cash session; revokes the active terminals of the register.</summary>
/// <param name="Id">The register.</param>
/// <param name="ExpectedVersion">The version the client read.</param>
[Audited(PermissionCodes.SettingsBranchesManage)]
public sealed record DeactivateRegisterCommand(Guid Id, int ExpectedVersion) : ICommand<RegisterDto>;

/// <summary>POST /registers/{id}/activate: needs an active branch.</summary>
/// <param name="Id">The register.</param>
/// <param name="ExpectedVersion">The version the client read.</param>
[Audited(PermissionCodes.SettingsBranchesManage)]
public sealed record ActivateRegisterCommand(Guid Id, int ExpectedVersion) : ICommand<RegisterDto>;
