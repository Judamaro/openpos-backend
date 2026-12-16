// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Modules.Organization.Contracts;

/// <summary>Whether a terminal can still authenticate.</summary>
public enum TerminalState
{
    /// <summary>The device token is valid.</summary>
    Active,

    /// <summary>The device token was revoked.</summary>
    Revoked,
}

/// <summary>A paired terminal with the register and branch it belongs to.</summary>
/// <param name="TerminalId">Identifier of the terminal.</param>
/// <param name="Name">Display name of the device.</param>
/// <param name="RegisterId">Register the terminal is paired to.</param>
/// <param name="RegisterName">Name of that register.</param>
/// <param name="BranchId">Branch of the register.</param>
/// <param name="Status">Whether the terminal is active or revoked.</param>
/// <param name="ClockSkewMs">Device clock minus server clock in milliseconds, as measured by the last heartbeat that carried the device time; null when it never did.</param>
public sealed record TerminalInfo(
    Guid TerminalId,
    string Name,
    Guid RegisterId,
    string RegisterName,
    Guid BranchId,
    TerminalState Status,
    long? ClockSkewMs = null)
{
    /// <summary>Gets a value indicating whether the terminal is active.</summary>
    public bool IsActive => Status == TerminalState.Active;
}

/// <summary>Resolves terminals, used by Identity (device token authentication, PIN login) and later by Sales and Cash.</summary>
public interface ITerminalDirectory
{
    /// <summary>Hashes <paramref name="deviceToken"/> (SHA-256) and finds the terminal, active or revoked. Null when unknown.</summary>
    /// <param name="deviceToken">The plain device token.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The terminal, or null when unknown.</returns>
    Task<TerminalInfo?> ResolveByDeviceTokenAsync(string deviceToken, CancellationToken cancellationToken = default);

    /// <summary>Finds a terminal by id.</summary>
    /// <param name="terminalId">Identifier of the terminal.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The terminal, or null when unknown.</returns>
    Task<TerminalInfo?> GetAsync(Guid terminalId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes the row of the terminal <c>FOR SHARE</c> in the transaction of the current session, so a revocation (which updates that row) waits for the caller's
    /// transaction, and returns whether the terminal is still active.
    /// </summary>
    /// <param name="terminalId">Identifier of the terminal.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when the terminal exists and is not revoked.</returns>
    Task<bool> LockActiveAsync(Guid terminalId, CancellationToken cancellationToken = default);
}

/// <summary>A branch as other modules see it.</summary>
/// <param name="Id">Identifier of the branch.</param>
/// <param name="Code">Unique code.</param>
/// <param name="Name">Display name.</param>
/// <param name="Timezone">IANA zone; null inherits the business time zone.</param>
/// <param name="IsMain">Whether it is the main branch.</param>
/// <param name="IsActive">Whether the branch operates.</param>
public sealed record BranchInfo(Guid Id, string Code, string Name, string? Timezone, bool IsMain, bool IsActive);

/// <summary>A cash register as other modules see it.</summary>
/// <param name="Id">Identifier of the register.</param>
/// <param name="BranchId">Branch of the register.</param>
/// <param name="Code">Code of the register.</param>
/// <param name="Name">Display name.</param>
/// <param name="TicketPrefix">Prefix of its ticket numbers.</param>
/// <param name="IsActive">Whether the register can be used: it is active and so is its branch.</param>
public sealed record RegisterInfo(Guid Id, Guid BranchId, string Code, string Name, string TicketPrefix, bool IsActive);

/// <summary>Resolves branches and registers for the other modules.</summary>
public interface IBranchDirectory
{
    /// <summary>Finds a branch by id.</summary>
    /// <param name="branchId">Identifier of the branch.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The branch, or null when unknown.</returns>
    Task<BranchInfo?> GetAsync(Guid branchId, CancellationToken cancellationToken = default);

    /// <summary>The main branch created by the setup wizard; null before setup.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The main branch, or null.</returns>
    Task<BranchInfo?> GetMainAsync(CancellationToken cancellationToken = default);

    /// <summary>Lists every branch ordered by name.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The branches.</returns>
    Task<IReadOnlyList<BranchInfo>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Finds a register by id.</summary>
    /// <param name="registerId">Identifier of the register.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The register, or null when unknown.</returns>
    Task<RegisterInfo?> GetRegisterAsync(Guid registerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a register like <see cref="GetRegisterAsync"/> and keeps its row locked <c>FOR SHARE</c> until the caller's transaction ends, so the
    /// register cannot be deactivated while the caller (for example opening a cash session) relies on it being active.
    /// </summary>
    /// <param name="registerId">Identifier of the register.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The register, or null when unknown.</returns>
    Task<RegisterInfo?> GetRegisterSharedLockAsync(Guid registerId, CancellationToken cancellationToken = default);
}
