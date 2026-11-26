// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Modules.Organization.Contracts;

public enum TerminalState
{
    Active,
    Revoked,
}

/// <summary>A paired terminal with the register and branch it belongs to.</summary>
public sealed record TerminalInfo(
    Guid TerminalId,
    string Name,
    Guid RegisterId,
    string RegisterName,
    Guid BranchId,
    TerminalState Status)
{
    public bool IsActive => Status == TerminalState.Active;
}

/// <summary>Resolves terminals, used by Identity (device token authentication, PIN login) and later by Sales and Cash.</summary>
public interface ITerminalDirectory
{
    /// <summary>Hashes <paramref name="deviceToken"/> (SHA-256) and finds the terminal, active or revoked. Null when unknown.</summary>
    Task<TerminalInfo?> ResolveByDeviceTokenAsync(string deviceToken, CancellationToken cancellationToken = default);

    Task<TerminalInfo?> GetAsync(Guid terminalId, CancellationToken cancellationToken = default);
}

public sealed record BranchInfo(Guid Id, string Code, string Name, string? Timezone, bool IsMain, bool IsActive);

public sealed record RegisterInfo(Guid Id, Guid BranchId, string Code, string Name, string TicketPrefix, bool IsActive);

public interface IBranchDirectory
{
    Task<BranchInfo?> GetAsync(Guid branchId, CancellationToken cancellationToken = default);

    /// <summary>The main branch created by the setup wizard; null before setup.</summary>
    Task<BranchInfo?> GetMainAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<BranchInfo>> ListAsync(CancellationToken cancellationToken = default);

    Task<RegisterInfo?> GetRegisterAsync(Guid registerId, CancellationToken cancellationToken = default);
}
