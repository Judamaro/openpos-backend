// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Terminals;

/// <summary>A branch as returned by the API.</summary>
/// <param name="Id">Identifier of the branch.</param>
/// <param name="Code">Unique code.</param>
/// <param name="Name">Display name.</param>
/// <param name="Address">Street address, if any.</param>
/// <param name="Phone">Phone number, if any.</param>
/// <param name="Timezone">IANA zone; null inherits the business time zone.</param>
/// <param name="FiscalEstablishmentCode">Fiscal establishment code, if any.</param>
/// <param name="Status">Whether the branch operates.</param>
/// <param name="IsMain">Whether it is the main branch.</param>
/// <param name="Version">Optimistic-concurrency version.</param>
public sealed record BranchDto(Guid Id, string Code, string Name, string? Address, string? Phone, string? Timezone, string? FiscalEstablishmentCode, BranchStatus Status, bool IsMain, int Version) : IVersioned
{
    /// <summary>Maps the aggregate to its DTO.</summary>
    /// <param name="branch">The branch.</param>
    /// <returns>The DTO.</returns>
    public static BranchDto From(Branch branch) =>
        new(branch.Id, branch.Code, branch.Name, branch.Address, branch.Phone, branch.Timezone, branch.FiscalEstablishmentCode, branch.Status, branch.IsMain, branch.Version);
}

/// <summary>A cash register as returned by the API.</summary>
/// <param name="Id">Identifier of the register.</param>
/// <param name="BranchId">Branch of the register.</param>
/// <param name="Code">Code, unique within the branch.</param>
/// <param name="Name">Display name.</param>
/// <param name="TicketPrefix">Prefix of its ticket numbers.</param>
/// <param name="NextTicketNumber">Number the next sale receives.</param>
/// <param name="Status">Whether the register can be used.</param>
/// <param name="DefaultPrinterId">Default receipt printer, if any.</param>
/// <param name="Version">Optimistic-concurrency version.</param>
public sealed record RegisterDto(Guid Id, Guid BranchId, string Code, string Name, string TicketPrefix, long NextTicketNumber, RegisterStatus Status, Guid? DefaultPrinterId, int Version) : IVersioned
{
    /// <summary>Maps the aggregate to its DTO.</summary>
    /// <param name="register">The register.</param>
    /// <returns>The DTO.</returns>
    public static RegisterDto From(Register register) =>
        new(register.Id, register.BranchId, register.Code, register.Name, register.TicketPrefix, register.NextTicketNumber, register.Status, register.DefaultPrinterId, register.Version);
}

/// <summary>A terminal as listed to administrators: never carries the token or its hash.</summary>
/// <param name="Id">Identifier of the terminal.</param>
/// <param name="RegisterId">Register the terminal is paired to.</param>
/// <param name="Name">Display name of the device.</param>
/// <param name="Platform">Platform of the device.</param>
/// <param name="AppVersion">App version of the last heartbeat, if any.</param>
/// <param name="LastSeenAt">Instant of the last heartbeat.</param>
/// <param name="Status">Whether the terminal is active or revoked.</param>
/// <param name="PairedAt">Instant it was paired.</param>
/// <param name="RevokedAt">Instant it was revoked, if it was.</param>
/// <param name="Version">Optimistic-concurrency version.</param>
/// <param name="ClockSkewMs">Device clock minus server clock in milliseconds at the last heartbeat that carried the device time.</param>
/// <param name="PendingOperations">Operations queued offline on the device at the last heartbeat.</param>
/// <param name="OldestPendingAt">Creation instant of the oldest queued operation, if any.</param>
public sealed record TerminalDto(Guid Id, Guid RegisterId, string Name, string Platform, string? AppVersion, DateTimeOffset? LastSeenAt, TerminalStatus Status, DateTimeOffset PairedAt, DateTimeOffset? RevokedAt, int Version, long? ClockSkewMs = null, int PendingOperations = 0, DateTimeOffset? OldestPendingAt = null) : IVersioned
{
    /// <summary>Maps the aggregate to its DTO.</summary>
    /// <param name="terminal">The terminal.</param>
    /// <returns>The DTO.</returns>
    public static TerminalDto From(Terminal terminal) =>
        new(terminal.Id, terminal.RegisterId, terminal.Name, terminal.Platform, terminal.AppVersion, terminal.LastSeenAt, terminal.Status, terminal.PairedAt, terminal.RevokedAt, terminal.Version, terminal.ClockSkewMs, terminal.PendingOperations, terminal.OldestPendingAt);
}

/// <summary>A freshly issued pairing code, shown once.</summary>
/// <param name="Code">The plain code.</param>
/// <param name="ExpiresAt">Instant the code expires.</param>
public sealed record PairingCodeDto(string Code, DateTimeOffset ExpiresAt);

/// <summary>The only response that ever contains the device token (256 bits, shown once).</summary>
/// <param name="TerminalId">Identifier of the new terminal.</param>
/// <param name="DeviceToken">The plain device token.</param>
/// <param name="RegisterId">Register the terminal is paired to.</param>
/// <param name="BranchId">Branch of the register.</param>
public sealed record PairedTerminalDto(Guid TerminalId, string DeviceToken, Guid RegisterId, Guid BranchId);

/// <summary>Answer to a terminal heartbeat.</summary>
/// <param name="ServerTime">Current server instant.</param>
/// <param name="TerminalId">Identifier of the terminal.</param>
/// <param name="RegisterId">Register the terminal is paired to.</param>
/// <param name="BranchId">Branch of the register.</param>
/// <param name="ClockSkewMs">Device clock minus server clock in milliseconds, stored from this or the last heartbeat that carried <c>client_time</c>; null when it never did.</param>
public sealed record HeartbeatDto(DateTimeOffset ServerTime, Guid TerminalId, Guid RegisterId, Guid BranchId, long? ClockSkewMs = null);
