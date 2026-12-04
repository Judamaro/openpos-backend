// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Branches;

/// <summary>POST /branches: creates an active, non-main branch (CFG-04).</summary>
/// <param name="Code">Unique code, 2 to 10 characters of A-Z, 0-9 and -.</param>
/// <param name="Name">Display name, 1 to 100 characters.</param>
/// <param name="Address">Street address, if any.</param>
/// <param name="Phone">Phone number, if any.</param>
/// <param name="Timezone">IANA zone; null inherits the business time zone.</param>
/// <param name="FiscalEstablishmentCode">Fiscal establishment code, if any.</param>
[Audited(PermissionCodes.SettingsBranchesManage)]
public sealed record CreateBranchCommand(string? Code, string? Name, string? Address, string? Phone, string? Timezone, string? FiscalEstablishmentCode) : ICommand<BranchDto>;

/// <summary>PATCH /branches/{id}: changes a branch; <c>ExpectedVersion</c> comes from <c>If-Match</c>. The code is immutable.</summary>
/// <param name="Id">The branch.</param>
/// <param name="ExpectedVersion">The version the client read.</param>
/// <param name="Patch">The fields to change.</param>
[Audited(PermissionCodes.SettingsBranchesManage)]
public sealed record UpdateBranchCommand(Guid Id, int ExpectedVersion, BranchPatch Patch) : ICommand<BranchDto>;

/// <summary>POST /branches/{id}/deactivate: needs a non-main branch without active registers.</summary>
/// <param name="Id">The branch.</param>
/// <param name="ExpectedVersion">The version the client read.</param>
[Audited(PermissionCodes.SettingsBranchesManage)]
public sealed record DeactivateBranchCommand(Guid Id, int ExpectedVersion) : ICommand<BranchDto>;

/// <summary>POST /branches/{id}/activate: has no preconditions.</summary>
/// <param name="Id">The branch.</param>
/// <param name="ExpectedVersion">The version the client read.</param>
[Audited(PermissionCodes.SettingsBranchesManage)]
public sealed record ActivateBranchCommand(Guid Id, int ExpectedVersion) : ICommand<BranchDto>;

/// <summary>POST /branches/{id}/make-main: atomically moves the main flag to an active branch.</summary>
/// <param name="Id">The branch that becomes the main one.</param>
/// <param name="ExpectedVersion">The version the client read.</param>
[Audited(PermissionCodes.SettingsBranchesManage)]
public sealed record MakeMainBranchCommand(Guid Id, int ExpectedVersion) : ICommand<BranchDto>;
