// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Organization.Domain;

public enum BranchStatus
{
    Active,
    Inactive,
}

public enum RegisterStatus
{
    Active,
    Inactive,
}

public enum TerminalStatus
{
    Active,
    Revoked,
}

/// <summary>A physical location of the business (CFG-04). The wizard creates the main one.</summary>
public sealed class Branch : AggregateRoot<Guid>
{
    private Branch()
    {
    }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string? Address { get; private set; }

    public string? Phone { get; private set; }

    /// <summary>IANA zone; null inherits the business time zone.</summary>
    public string? Timezone { get; private set; }

    public string? FiscalEstablishmentCode { get; private set; }

    public BranchStatus Status { get; private set; } = BranchStatus.Active;

    public bool IsMain { get; private set; }

    public static Branch CreateMain(string code, string name, string? address, string? phone) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            Code = code.Trim().ToUpperInvariant(),
            Name = name.Trim(),
            Address = string.IsNullOrWhiteSpace(address) ? null : address.Trim(),
            Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim(),
            IsMain = true,
        };
}

/// <summary>A cash register (caja) of a branch. Owns the gap-free ticket counter (CFG-04).</summary>
public sealed class Register : AggregateRoot<Guid>
{
    private Register()
    {
    }

    public Guid BranchId { get; private set; }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string TicketPrefix { get; private set; } = string.Empty;

    /// <summary>The number the next sale of this register receives. Only the allocator, under a row lock, increments it.</summary>
    public long NextTicketNumber { get; private set; } = 1;

    public RegisterStatus Status { get; private set; } = RegisterStatus.Active;

    public Guid? DefaultPrinterId { get; private set; }

    public static Register Create(Guid branchId, string code, string name, string ticketPrefix) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BranchId = branchId,
            Code = code.Trim().ToUpperInvariant(),
            Name = name.Trim(),
            TicketPrefix = ticketPrefix.Trim(),
            NextTicketNumber = 1,
        };
}

/// <summary>Zero-padded ticket numbers: <c>prefix + number</c> padded to a fixed width.</summary>
public static class TicketNumbering
{
    public const int Digits = 8;

    public static string Format(string prefix, long number) => prefix + number.ToString($"D{Digits}", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>A paired device. Its identity is the device token; only the SHA-256 hash is stored (CFG-04).</summary>
public sealed class Terminal : AggregateRoot<Guid>
{
    private Terminal()
    {
    }

    public Guid RegisterId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string DeviceTokenHash { get; private set; } = string.Empty;

    public string Platform { get; private set; } = string.Empty;

    public string? AppVersion { get; private set; }

    public DateTimeOffset? LastSeenAt { get; private set; }

    public TerminalStatus Status { get; private set; } = TerminalStatus.Active;

    public DateTimeOffset PairedAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public bool IsActive => Status == TerminalStatus.Active;

    public static Terminal Pair(Guid registerId, string name, string platform, string deviceTokenHash, DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            RegisterId = registerId,
            Name = name.Trim(),
            Platform = string.IsNullOrWhiteSpace(platform) ? "unknown" : platform.Trim(),
            DeviceTokenHash = deviceTokenHash,
            PairedAt = now,
            LastSeenAt = now,
        };

    /// <summary>Revokes the device token. Idempotent: returns false when the terminal was already revoked.</summary>
    public bool Revoke(DateTimeOffset now)
    {
        if (!IsActive)
        {
            return false;
        }

        Status = TerminalStatus.Revoked;
        RevokedAt = now;
        return true;
    }

    public Result Heartbeat(DateTimeOffset now, string? appVersion)
    {
        if (!IsActive)
        {
            return Error.From(ErrorCodes.Unauthenticated, detail: "The terminal was revoked");
        }

        LastSeenAt = now;
        if (!string.IsNullOrWhiteSpace(appVersion))
        {
            AppVersion = appVersion.Trim();
        }

        return Result.Success();
    }
}

/// <summary>Single-use pairing code of a register: 8 characters, 10 minutes, stored hashed (CFG-04).</summary>
public sealed class TerminalPairingCode
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private TerminalPairingCode()
    {
    }

    public string CodeHash { get; private set; } = string.Empty;

    public Guid RegisterId { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? UsedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static TerminalPairingCode Issue(string codeHash, Guid registerId, DateTimeOffset now, Guid? createdBy) =>
        new() { CodeHash = codeHash, RegisterId = registerId, CreatedAt = now, ExpiresAt = now + Lifetime, CreatedBy = createdBy };
}

/// <summary>ISO 4217 currency (reference data).</summary>
public sealed class CurrencyEntry
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public int MinorUnits { get; set; }

    public string Symbol { get; set; } = string.Empty;
}

public enum DenominationType
{
    Bill,
    Coin,
}

/// <summary>A bill or coin of a currency used by the cash count.</summary>
public sealed class CurrencyDenomination
{
    public Guid Id { get; set; }

    public string CurrencyCode { get; set; } = string.Empty;

    public decimal Value { get; set; }

    public DenominationType Kind { get; set; }
}
