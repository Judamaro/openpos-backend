// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Terminals;

/// <summary>Lists the branches ordered by name.</summary>
/// <param name="Status">Optional status filter: ACTIVE or INACTIVE.</param>
public sealed record ListBranchesQuery(string? Status = null) : IQuery<IReadOnlyList<BranchDto>>;

/// <summary>Gets one branch.</summary>
/// <param name="Id">Identifier of the branch.</param>
public sealed record GetBranchQuery(Guid Id) : IQuery<BranchDto>;

/// <summary>Lists the registers ordered by name.</summary>
/// <param name="BranchId">Optional branch filter.</param>
/// <param name="Status">Optional status filter: ACTIVE or INACTIVE.</param>
public sealed record ListRegistersQuery(Guid? BranchId, string? Status = null) : IQuery<IReadOnlyList<RegisterDto>>;

/// <summary>Gets one register.</summary>
/// <param name="Id">Identifier of the register.</param>
public sealed record GetRegisterQuery(Guid Id) : IQuery<RegisterDto>;

/// <summary>Lists the terminals ordered by name.</summary>
/// <param name="RegisterId">Optional register filter.</param>
public sealed record ListTerminalsQuery(Guid? RegisterId) : IQuery<IReadOnlyList<TerminalDto>>;

/// <summary>Gets one terminal.</summary>
/// <param name="Id">Identifier of the terminal.</param>
public sealed record GetTerminalQuery(Guid Id) : IQuery<TerminalDto>;

/// <summary>Issues an 8-character pairing code valid for 10 minutes; only its hash is stored.</summary>
/// <param name="RegisterId">Register to pair.</param>
public sealed record CreatePairingCodeCommand(Guid RegisterId) : ICommand<PairingCodeDto>;

/// <summary>Public: exchanges a valid pairing code for a terminal identity (device token, shown once).</summary>
/// <param name="Code">The pairing code as typed.</param>
/// <param name="Name">Display name of the device.</param>
/// <param name="Platform">Platform of the device.</param>
public sealed record PairTerminalCommand(string Code, string Name, string? Platform) : ICommand<PairedTerminalDto>
{
    /// <summary>Codes are compared case-insensitively and ignore spaces and dashes typed by the user.</summary>
    /// <param name="code">The code as typed.</param>
    /// <returns>The upper-case letters and digits of the code.</returns>
    public static string NormalizeCode(string code) =>
        new(code.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
}

/// <summary>Revokes the device token and every auth session of the terminal (CFG-04).</summary>
/// <param name="TerminalId">The terminal to revoke.</param>
public sealed record RevokeTerminalCommand(Guid TerminalId) : ICommand<TerminalDto>;

/// <summary>Public (authenticated by its device token): the terminal reports it is alive.</summary>
/// <param name="DeviceToken">The plain device token from the <c>X-Device-Token</c> header.</param>
/// <param name="AppVersion">App version of the device, if reported.</param>
/// <param name="Report">The offline report of the device (clock, queue), if it sent one (OFF-01 RN-2).</param>
public sealed record TerminalHeartbeatCommand(string? DeviceToken, string? AppVersion, HeartbeatReport? Report = null) : ICommand<HeartbeatDto>;

/// <summary>Renames a terminal (CFG-04 RN-9); <c>ExpectedVersion</c> comes from <c>If-Match</c>.</summary>
/// <param name="TerminalId">The terminal to rename.</param>
/// <param name="ExpectedVersion">The version the client read.</param>
/// <param name="Name">The new display name, 1 to 60 characters.</param>
[Audited(PermissionCodes.SettingsBranchesManage)]
public sealed record RenameTerminalCommand(Guid TerminalId, int ExpectedVersion, string? Name) : ICommand<TerminalDto>;
