// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Modules.Organization.Domain;
using OpenPos.SharedKernel.Domain;

namespace OpenPos.Modules.Organization.Application.Terminals;

public sealed record BranchDto(Guid Id, string Code, string Name, string? Address, string? Phone, string? Timezone, string? FiscalEstablishmentCode, BranchStatus Status, bool IsMain, int Version) : IVersioned
{
    public static BranchDto From(Branch b) => new(b.Id, b.Code, b.Name, b.Address, b.Phone, b.Timezone, b.FiscalEstablishmentCode, b.Status, b.IsMain, b.Version);
}

public sealed record RegisterDto(Guid Id, Guid BranchId, string Code, string Name, string TicketPrefix, long NextTicketNumber, RegisterStatus Status, Guid? DefaultPrinterId, int Version) : IVersioned
{
    public static RegisterDto From(Register r) => new(r.Id, r.BranchId, r.Code, r.Name, r.TicketPrefix, r.NextTicketNumber, r.Status, r.DefaultPrinterId, r.Version);
}

/// <summary>A terminal as listed to administrators: never carries the token or its hash.</summary>
public sealed record TerminalDto(Guid Id, Guid RegisterId, string Name, string Platform, string? AppVersion, DateTimeOffset? LastSeenAt, TerminalStatus Status, DateTimeOffset PairedAt, DateTimeOffset? RevokedAt, int Version) : IVersioned
{
    public static TerminalDto From(Terminal t) => new(t.Id, t.RegisterId, t.Name, t.Platform, t.AppVersion, t.LastSeenAt, t.Status, t.PairedAt, t.RevokedAt, t.Version);
}

public sealed record PairingCodeDto(string Code, DateTimeOffset ExpiresAt);

/// <summary>The only response that ever contains the device token (256 bits, shown once).</summary>
public sealed record PairedTerminalDto(Guid TerminalId, string DeviceToken, Guid RegisterId, Guid BranchId);

public sealed record HeartbeatDto(DateTimeOffset ServerTime, Guid TerminalId, Guid RegisterId, Guid BranchId);
